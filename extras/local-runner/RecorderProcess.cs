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

using System.ComponentModel;
using System.Diagnostics;

namespace JMeter.LocalRunner;

internal sealed class RecorderProcess : IDisposable
{
    private const string ReadyPrefix = "JMETER_RECORDER_READY ";
    private readonly Process process;
    private readonly TaskCompletionSource<int> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? error;

    internal RecorderProcess(string launcher, int port, string output, string config)
    {
        string bin = Path.GetDirectoryName(launcher)!;
        string home = Directory.GetParent(bin)!.FullName;
        string logs = Path.Combine(Path.GetDirectoryName(output)!, "recorder.log");
        var start = JMeterProcess.CreateJavaStartInfo(launcher);
        start.RedirectStandardInput = true;
        foreach (string argument in new[]
        {
            $"-Dlog4j.configurationFile={Path.Combine(bin, "log4j2.xml")}", $"-Djmeter.logfile={logs}", "-cp",
            string.Join(Path.PathSeparator, launcher, Path.Combine(home, "lib", "*"), Path.Combine(home, "lib", "ext", "*")),
            "org.apache.jmeter.protocol.http.proxy.HeadlessRecorder", home, port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            output, config
        })
        {
            start.ArgumentList.Add(argument);
        }
        process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data?.StartsWith(ReadyPrefix, StringComparison.Ordinal) == true
                && int.TryParse(e.Data.AsSpan(ReadyPrefix.Length), out int bound) && bound is > 0 and <= 65535)
            {
                ready.TrySetResult(bound);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                error = e.Data;
            }
        };
    }

    internal async Task<int> StartAsync()
    {
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        Task exit = process.WaitForExitAsync();
        if (await Task.WhenAny(ready.Task, exit, Task.Delay(TimeSpan.FromSeconds(90))) == ready.Task)
        {
            return await ready.Task;
        }
        throw new IOException(exit.IsCompleted ? Failure() : "The recorder did not start within 90 seconds.");
    }

    internal async Task StopAsync()
    {
        await process.StandardInput.WriteLineAsync("STOP");
        await process.StandardInput.FlushAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));
        if (process.ExitCode != 0)
        {
            throw new IOException(Failure());
        }
    }

    internal Task WatchAsync() => process.WaitForExitAsync();

    internal string Failure() => error ?? $"Recorder exited with code {process.ExitCode}. See recorder.log.";

    public void Dispose()
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
        }
        finally
        {
            process.Dispose();
        }
    }
}
