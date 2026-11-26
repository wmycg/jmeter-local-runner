// Licensed to the Apache Software Foundation (ASF) under one or more
// contributor license agreements. See the NOTICE file distributed with
// this work for additional information regarding copyright ownership.
// The ASF licenses this file to You under the Apache License, Version 2.0
// (the "License"); you may not use this file except in compliance with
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
using System.Text;
using System.Text.Json;

namespace JMeter.LocalRunner;

internal sealed class FunctionHelperSession : IDisposable
{
    private const string Prefix = "JMETER_FUNCTION_V1 ";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Process process;
    private readonly string logPath;

    internal FunctionHelperSession(string launcher)
    {
        logPath = Path.Combine(Path.GetTempPath(), $"jmeter-function-helper-{Guid.NewGuid():N}.log");
        ProcessStartInfo start = JMeterProcess.CreateJavaStartInfo(launcher);
        start.RedirectStandardInput = true;
        start.StandardInputEncoding = start.StandardOutputEncoding = new UTF8Encoding(false);
        foreach (string argument in new[] { "-jar", launcher, "--function-helper", "-j", logPath })
        {
            start.ArgumentList.Add(argument);
        }
        process = new Process { StartInfo = start };
    }

    internal Task<Entry[]> StartAsync(CancellationToken cancellationToken)
    {
        process.Start();
        process.BeginErrorReadLine();
        return ReadMessageAsync<Entry[]>(cancellationToken);
    }

    internal async Task<Preview> RequestAsync(string command, string? expression, CancellationToken cancellationToken)
    {
        string request = JsonSerializer.Serialize(new { command, expression }, Json);
        await process.StandardInput.WriteLineAsync(request.AsMemory(), cancellationToken);
        return await ReadMessageAsync<Preview>(cancellationToken);
    }

    private async Task<T> ReadMessageAsync<T>(CancellationToken cancellationToken)
    {
        string? line;
        while ((line = await process.StandardOutput.ReadLineAsync(cancellationToken)) is not null)
        {
            if (line.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return JsonSerializer.Deserialize<T>(line.AsSpan(Prefix.Length), Json)
                    ?? throw new IOException("The JMeter engine returned an empty Function Helper response.");
            }
            if (line.StartsWith("An error occurred:", StringComparison.Ordinal) ||
                line.StartsWith("Incorrect Usage:", StringComparison.Ordinal))
            {
                throw new IOException(line);
            }
        }
        throw new IOException("The selected JMeter engine did not return Function Helper data. Use a distribution built from this repository.");
    }

    public void Dispose()
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(milliseconds: 1000);
            }
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
        }
        finally
        {
            process.Dispose();
        }
        try
        {
            File.Delete(logPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    internal sealed record Entry(string Name, string[] Arguments)
    {
        public override string ToString() => Name;
    }

    internal sealed record Preview(string Result, Dictionary<string, string> Variables, string? Error);
}
