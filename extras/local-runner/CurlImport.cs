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
using System.Text;
using System.Xml;

namespace JMeter.LocalRunner;

internal sealed partial class RunnerWindow
{
    private async Task ImportCurlAsync()
    {
        if (state != RunState.Idle)
        {
            return;
        }

        using var dialog = new Form
        {
            Text = "Import cURL", ClientSize = new Size(660, 360), MinimumSize = new Size(460, 250),
            StartPosition = FormStartPosition.CenterParent, Font = Font, Padding = new Padding(8)
        };
        using var commandFont = new Font(FontFamily.GenericMonospace, Font.Size);
        var commands = new TextBox
        {
            Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both, WordWrap = false,
            AcceptsReturn = true, Font = commandFont, AccessibleName = "cURL commands"
        };
        var headerCookies = new CheckBox { Text = "Add Cookie headers to a Cookie Manager", AutoSize = true };
        var browse = new Button { Text = "Open file...", AutoSize = true };
        var import = new Button { Text = "Import", AutoSize = true, DialogResult = DialogResult.OK, Enabled = false };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0)
        };
        actions.Controls.AddRange([cancel, import, browse, headerCookies]);
        dialog.Controls.Add(commands);
        dialog.Controls.Add(actions);
        dialog.AcceptButton = import;
        dialog.CancelButton = cancel;
        commands.TextChanged += (_, _) => import.Enabled = !string.IsNullOrWhiteSpace(commands.Text);
        string? commandDirectory = planPath is null ? null : Path.GetDirectoryName(planPath);
        browse.Click += (_, _) =>
        {
            using var selection = new OpenFileDialog
            {
                Filter = "cURL command files|*.txt;*.curl;*.sh;*.cmd|All files|*.*", CheckFileExists = true
            };
            if (selection.ShowDialog(dialog) == DialogResult.OK)
            {
                try
                {
                    commands.Text = File.ReadAllText(selection.FileName);
                    commandDirectory = Path.GetDirectoryName(selection.FileName);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    MessageBox.Show(dialog, ex.Message, "Import cURL", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        };

        if (dialog.ShowDialog(this) != DialogResult.OK || FindSelectedLauncher() is not string jarPath)
        {
            return;
        }
        TreeNode? row = null;
        if (Descendants(tree.Nodes).Any(node => HoldsRequests((JmxPlan.Node)node.Tag!)))
        {
            row = ChooseTreeTarget("Import target", HoldsRequests,
                tree.SelectedNode is null ? null : TreePath(tree.SelectedNode));
            if (row is null)
            {
                return;
            }
        }

        SetState(RunState.Reporting, "Importing cURL...");
        string? output = null;
        try
        {
            output = Path.GetTempFileName();
            string bin = Path.GetDirectoryName(jarPath)!;
            string home = Directory.GetParent(bin)!.FullName;
            var start = JMeterProcess.CreateJavaStartInfo(jarPath);
            start.WorkingDirectory = commandDirectory ?? bin;
            start.RedirectStandardInput = true;
            start.StandardInputEncoding = new UTF8Encoding(false);
            foreach (string argument in new[]
            {
                $"-Dlog4j.configurationFile={Path.Combine(bin, "log4j2.xml")}",
                $"-Djmeter.logfile={Path.ChangeExtension(output, "log")}", "-cp",
                string.Join(Path.PathSeparator, jarPath, Path.Combine(home, "lib", "*"), Path.Combine(home, "lib", "ext", "*")),
                "org.apache.jmeter.protocol.http.curl.CurlImporter", home, output, headerCookies.Checked ? "true" : "false"
            })
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start) ?? throw new IOException("Could not start the JMeter engine.");
            try
            {
                Task<string> standardError = process.StandardError.ReadToEndAsync();
                Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                await process.StandardInput.WriteAsync(commands.Text.AsMemory(), timeout.Token);
                process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token);
                await standardOutput;
                string error = (await standardError).Trim();
                if (process.ExitCode != 0)
                {
                    throw new IOException(error.Length == 0 ? "cURL import failed." : error);
                }
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }

            var nodes = JmxPlan.OpenFragment(output);
            RecordEdit(new object());
            JmxPlan.Node destination;
            if (row is null)
            {
                TreeNode root = tree.Nodes[0];
                destination = plan.Root.Add("Thread Group", "ThreadGroup", "ThreadGroupGui");
                row = MakeTreeNode(destination);
                root.Nodes.Add(row);
            }
            else
            {
                destination = (JmxPlan.Node)row.Tag!;
            }
            foreach (JmxPlan.Node node in nodes)
            {
                row.Nodes.Add(MakeTreeNode(destination.Append(node)));
            }
            row.Expand();
            tree.SelectedNode = row;
            MarkDirty();
            status.Text = $"Imported {nodes.Count} HTTP request(s) into {destination.Name}.";
        }
        catch (OperationCanceledException)
        {
            status.Text = "cURL import timed out.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or XmlException
            or InvalidDataException or FormatException)
        {
            status.Text = "cURL import failed.";
            MessageBox.Show(this, ex.Message, "Import cURL", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (output is not null)
            {
                TryDeleteImportFile(output);
                TryDeleteImportFile(Path.ChangeExtension(output, "log"));
            }
            state = RunState.Idle;
            RefreshActions();
        }
    }

    private static void TryDeleteImportFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex.Message);
        }
    }
}
