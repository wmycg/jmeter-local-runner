// Licensed to the Apache Software Foundation (ASF) under one or more
// contributor license agreements. See the NOTICE file distributed with
// this work for additional information regarding copyright ownership.
// The ASF licenses this file to You under the Apache License, Version 2.0
// (the "License"). You may not use this file except in compliance with
// the License. You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace JMeter.LocalRunner;

internal sealed class JMeterProcess(string jar)
{
    private const string PortPrefix =
        "Waiting for possible Shutdown/StopTestNow/HeapDump/ThreadDump message on port ";
    private static readonly string[] JavaOptions =
        ["HEAP", "VERBOSE_GC", "GC_ALGO", "JMETER_LANGUAGE", "RUN_IN_DOCKER", "JVM_ARGS"];
    private static readonly string[] ModuleAccess =
        ["java.lang", "java.lang.invoke", "java.lang.reflect", "java.util", "java.text"];

    public static Task ShutdownAsync(int port, bool immediate = false)
    {
        return SendCommandAsync(port, immediate ? "StopTestNow" : "Shutdown");
    }

    private static async Task SendCommandAsync(int port, string command)
    {
        using var client = new UdpClient();
        await client.SendAsync(Encoding.ASCII.GetBytes(command), new IPEndPoint(IPAddress.Loopback, port));
    }

    public Task<ExitResult> RunAsync(string plan, string folder, IProgress<int> stopPort, string? mode = null,
        RemoteRun? remote = null, IProgress<LiveSampleInterval>? liveMetrics = null)
    {
        List<string> arguments = [
            "-n", "-t", plan, "-l", Path.Combine(folder, "results.jtl"),
            "-j", Path.Combine(folder, "jmeter.log"),
            "-Jjmeter.save.saveservice.output_format=csv",
            "-Jsummariser.name=",
            "-Jjmeterengine.nongui.port=4445", "-Jjmeterengine.nongui.maxport=4455"
        ];
        arguments.Add($"-Jjmeterengine.nongui.live_metrics={(liveMetrics is null ? "false" : "true")}");
        if (mode is not null)
        {
            arguments.AddRange(["--execution-mode", mode]);
        }
        if (remote is not null)
        {
            if (remote.Hosts.Length == 0)
            {
                arguments.Add("-r");
            }
            else
            {
                arguments.AddRange(["-R", remote.Hosts]);
            }
            if (remote.ExitAfterTest)
            {
                arguments.Add("-X");
            }
        }
        return LaunchAsync(arguments.ToArray(), stopPort, liveMetrics);
    }

    public Task<ExitResult> ReportAsync(string folder, string output)
    {
        return LaunchAsync([
            "-g", Path.Combine(folder, "results.jtl"), "-o", output,
            "-j", Path.Combine(folder, "report.log")
        ], null);
    }

    public Task<ExitResult> SchematicAsync(string plan, string output, string folder)
    {
        return LaunchAsync(["--generate-schematic", plan, output,
            "-j", Path.Combine(folder, "schematic.log")], null);
    }

    internal static ProcessStartInfo CreateJavaStartInfo(string launcher, bool loadTest = false)
    {
        var start = new ProcessStartInfo
        {
            FileName = FindJava(launcher),
            WorkingDirectory = Path.GetDirectoryName(launcher)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("JMETER_COMPLETE_ARGS")))
        {
            foreach (string package in ModuleAccess)
            {
                start.ArgumentList.Add($"--add-opens=java.base/{package}=ALL-UNNAMED");
            }
            if (loadTest)
            {
                AddJavaOptions(start, "-XX:+HeapDumpOnOutOfMemoryError");
            }
            foreach (string variable in JavaOptions)
            {
                AddJavaOptions(start, Environment.GetEnvironmentVariable(variable));
            }
        }
        else
        {
            AddJavaOptions(start, Environment.GetEnvironmentVariable("JVM_ARGS"));
        }
        start.ArgumentList.Add("-Djava.awt.headless=true");
        return start;
    }

    private static string FindJava(string launcher)
    {
        string? javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(javaHome))
        {
            string configured = Path.Combine(javaHome, "bin", "java.exe");
            if (File.Exists(configured))
            {
                return configured;
            }
        }

        string engineRuntime = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(launcher)!,
            "..", "runtime", "java", "bin", "java.exe"));
        if (File.Exists(engineRuntime))
        {
            return engineRuntime;
        }

        string desktopRuntime = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "runtime", "java", "bin", "java.exe"));
        return File.Exists(desktopRuntime) ? desktopRuntime : "java.exe";
    }

    private static void AddJavaOptions(ProcessStartInfo start, string? options)
    {
        if (string.IsNullOrWhiteSpace(options))
        {
            return;
        }
        // Windows treats the first token as the executable, which has different quoting rules.
        IntPtr arguments = CommandLineToArgvW("java " + options, out int count);
        if (arguments == IntPtr.Zero)
        {
            throw new System.ComponentModel.Win32Exception();
        }
        try
        {
            for (int i = 1; i < count; i++)
            {
                IntPtr argument = Marshal.ReadIntPtr(arguments, i * IntPtr.Size);
                start.ArgumentList.Add(Marshal.PtrToStringUni(argument)!);
            }
        }
        finally
        {
            LocalFree(arguments);
        }
    }

    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string command, out int count);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr LocalFree(IntPtr handle);

    private async Task<ExitResult> LaunchAsync(string[] arguments, IProgress<int>? stopPort,
        IProgress<LiveSampleInterval>? liveMetrics = null)
    {
        var start = CreateJavaStartInfo(jar, loadTest: stopPort is not null);
        start.ArgumentList.Add("-jar");
        start.ArgumentList.Add(jar);
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        string? lastError = null;
        string? startupError = null;
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                lastError = e.Data;
            }
        };
        process.OutputDataReceived += (_, e) =>
        {
            string? line = e.Data;
            if (line is null)
            {
                return;
            }
            if (liveMetrics is not null && LiveSampleInterval.Parse(line) is { } interval)
            {
                liveMetrics.Report(interval);
                return;
            }
            if (line.StartsWith(PortPrefix, StringComparison.Ordinal)
                && int.TryParse(line.AsSpan(PortPrefix.Length), out int port)
                && port is > 1000 and <= 65535)
            {
                stopPort?.Report(port);
            }
            if (line.StartsWith("An error occurred:", StringComparison.Ordinal)
                || line.StartsWith("Incorrect Usage:", StringComparison.Ordinal)
                || line.StartsWith("Error: ", StringComparison.Ordinal)
                || line.StartsWith("Error in NonGUIDriver ", StringComparison.Ordinal))
            {
                startupError = line;
            }
        };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();
        return new ExitResult(process.ExitCode, startupError, lastError);
    }

    internal sealed record ExitResult(int Code, string? StartupError, string? LastError)
    {
        public bool Succeeded => Code == 0 && StartupError is null;
        public string ErrorMessage => StartupError ?? LastError ?? $"JMeter exited with code {Code}.";
    }

    internal sealed record RemoteRun(string Hosts, bool ExitAfterTest);
}
