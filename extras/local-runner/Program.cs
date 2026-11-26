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
using System.Net.Sockets;

namespace JMeter.LocalRunner;

internal static class Program
{
    [STAThread]
    private static void Main(string[] arguments)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new RunnerWindow(arguments.FirstOrDefault()));
    }
}

internal sealed partial class RunnerWindow : Form
{
    private enum RunState { Idle, Running, Stopping, Reporting, Recording }

    private RunState state;
    private int? stopPort;
    private string? runFolder;
    private string? reportIndex;
    private JMeterProcess? completedRun;

    public RunnerWindow(string? initialPlan)
    {
        BuildWorkspace();
        RefreshActions();
        if (initialPlan is not null)
        {
            Shown += (_, _) => LoadPlan(Path.GetFullPath(initialPlan));
        }
    }

    private static string? FindLauncher()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string candidate = Path.Combine(folder.FullName, "bin", "ApacheJMeter.jar");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            if (File.Exists(Path.Combine(folder.FullName, "gradlew")))
            {
                string local = Path.Combine(folder.FullName, "local");
                if (Directory.Exists(local))
                {
                    string[] launchers = Directory.EnumerateDirectories(local, "apache-jmeter-*")
                        .Select(path => Path.Combine(path, "bin", "ApacheJMeter.jar"))
                        .Where(File.Exists)
                        .Take(2)
                        .ToArray();
                    if (launchers.Length == 1)
                    {
                        return launchers[0];
                    }
                }
                return null;
            }
        }
        return null;
    }

    private static void AddPathRow(TableLayoutPanel layout, int row, string label, TextBox text, Button button)
    {
        layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        text.AccessibleName = label;
        text.Margin = new Padding(8, 5, 8, 5);
        layout.Controls.Add(text, 1, row);
        layout.Controls.Add(button, 2, row);
    }

    private async Task RunAsync(string? mode = null, JMeterProcess.RemoteRun? remote = null)
    {
        if (FindSelectedLauncher() is not string jarPath)
        {
            return;
        }
        if ((dirty || !File.Exists(planPath)) && !SavePlan())
        {
            return;
        }
        string input = planPath!;

        var worker = new JMeterProcess(jarPath);
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JMeter", "LocalRunner", "runs", $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        completedRun = null;
        reportIndex = null;
        stopPort = null;
        runFolder = null;
        bool trackLive = collectLive.Checked;
        liveResults.BeginRun(trackLive);
        if (trackLive)
        {
            workspaceTabs.SelectedTab = liveTab;
        }
        SetState(RunState.Running, "Starting JMeter...");
        try
        {
            Directory.CreateDirectory(folder);
            runFolder = folder;
            RefreshActions();
            var port = new Progress<int>(value =>
            {
                if (runFolder == folder && state == RunState.Running)
                {
                    stopPort = value;
                    SetState(RunState.Running, "Running");
                }
            });
            var metrics = trackLive ? new Progress<LiveSampleInterval>(interval =>
            {
                if (runFolder == folder)
                {
                    liveResults.Add(interval);
                }
            }) : null;
            JMeterProcess.ExitResult result = await worker.RunAsync(input, folder, port, mode, remote, metrics);
            if (!result.Succeeded)
            {
                status.Text = result.ErrorMessage;
                return;
            }
            bool hasResults = File.Exists(Path.Combine(folder, "results.jtl"));
            if (hasResults)
            {
                completedRun = worker;
            }
            status.Text = hasResults ? "Finished" : "Finished without a results file.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            status.Text = e.Message;
        }
        finally
        {
            liveResults.EndRun();
            stopPort = null;
            state = RunState.Idle;
            RefreshActions();
        }
    }

    private async Task StopAsync(bool immediate = false)
    {
        if (stopPort is not int port)
        {
            return;
        }
        SetState(RunState.Stopping, immediate ? "Stopping now..." : "Stopping after the current samples finish...");
        try
        {
            await JMeterProcess.ShutdownAsync(port, immediate);
        }
        catch (SocketException e)
        {
            if (state == RunState.Stopping)
            {
                SetState(RunState.Running, e.Message);
            }
        }
    }

    private string? FindSelectedLauncher()
    {
        if (!IsLauncher(launcher))
        {
            SelectLauncher();
        }
        if (IsLauncher(launcher))
        {
            return Path.GetFullPath(launcher!);
        }
        status.Text = "Select ApacheJMeter.jar from a built JMeter distribution.";
        return null;
    }

    private static bool IsLauncher(string? path) =>
        File.Exists(path) && string.Equals(Path.GetFileName(path), "ApacheJMeter.jar", StringComparison.OrdinalIgnoreCase);

    private async Task ReportAsync()
    {
        if (reportIndex is not null)
        {
            OpenPath(reportIndex);
            return;
        }
        if (completedRun is null || runFolder is null)
        {
            return;
        }
        string output = Path.Combine(runFolder, "report");
        for (int attempt = 2; Directory.Exists(output); attempt++)
        {
            output = Path.Combine(runFolder, $"report-{attempt}");
        }
        SetState(RunState.Reporting, "Generating report...");
        try
        {
            JMeterProcess.ExitResult result = await completedRun.ReportAsync(runFolder, output);
            string index = Path.Combine(output, "index.html");
            if (result.Succeeded && File.Exists(index))
            {
                reportIndex = index;
                status.Text = "Report ready";
                OpenPath(index);
            }
            else
            {
                status.Text = result.Succeeded ? "Report unavailable. Check report.log." : result.ErrorMessage;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            status.Text = e.Message;
        }
        finally
        {
            state = RunState.Idle;
            RefreshActions();
        }
    }

    private void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception e)
        {
            status.Text = e.Message;
        }
    }

    private void SetState(RunState value, string message)
    {
        state = value;
        status.Text = message;
        RefreshActions();
    }

    private void RefreshActions()
    {
        bool idle = state == RunState.Idle;
        newPlan.Enabled = templates.Enabled = openPlan.Enabled = savePlan.Enabled = add.Enabled = start.Enabled = idle;
        file.Enabled = edit.Enabled = tree.Enabled = editor.Enabled = idle;
        stop.Enabled = state == RunState.Running && stopPort.HasValue;
        stopNow.Enabled = stopNowButton.Enabled = stopPort.HasValue && state is RunState.Running or RunState.Stopping;
        stopRecording.Enabled = recorderStop is not null && !recorderStop.Task.IsCompleted;
        startWithoutTimers.Enabled = startWithoutTimersButton.Enabled = validatePlan.Enabled = remoteStart.Enabled = idle;
        collectLive.Enabled = idle;
        tools.Enabled = idle;
        search.Enabled = idle;
        report.Enabled = idle && completedRun is not null;
        report.ToolTipText = reportIndex is null ? "Generate HTML report" : "Open HTML report";
        openFolder.Enabled = idle && runFolder is not null;
        results.Enabled = idle && runFolder is not null && File.Exists(Path.Combine(runFolder, "results.jtl"));
        log.Enabled = runFolder is not null;
        RefreshPlanTools();
        runLog.SetRun(runFolder is null ? null : Path.Combine(runFolder, "jmeter.log"),
            state is RunState.Running or RunState.Stopping);
        foreach (var (menu, button) in menuCommands)
        {
            menu.Enabled = button.Enabled;
        }
    }
}
