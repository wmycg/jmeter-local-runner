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
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace JMeter.LocalRunner;

internal sealed partial class RunnerWindow
{
    private readonly ToolStripMenuItem stopRecording = new("Stop &Recording");
    private TaskCompletionSource? recorderStop;

    private static string[] TreePath(TreeNode row)
    {
        var names = new Stack<string>();
        for (TreeNode? cursor = row; cursor is not null; cursor = cursor.Parent)
        {
            names.Push(cursor.Text);
        }
        return [.. names];
    }

    private TreeNode? ChooseTreeTarget(string title, Func<JmxPlan.Node, bool> accepts, string[]? current = null)
    {
        using var dialog = new Form
        {
            Text = title, ClientSize = new Size(530, 440), StartPosition = FormStartPosition.CenterParent,
            MinimumSize = new Size(380, 270), Font = Font
        };
        var choices = new TreeView { Dock = DockStyle.Fill, HideSelection = false, AccessibleName = title };
        var choose = new Button { Text = "Select", AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6)
        };
        actions.Controls.AddRange([cancel, choose]);
        dialog.Controls.Add(choices);
        dialog.Controls.Add(actions);
        dialog.AcceptButton = choose;
        dialog.CancelButton = cancel;

        TreeNode? first = null;
        TreeNode? preferred = null;
        TreeNode CopyChoice(TreeNode source)
        {
            var node = (JmxPlan.Node)source.Tag!;
            bool selectable = accepts(node);
            var row = new TreeNode(source.Text) { Tag = source, ForeColor = selectable ? SystemColors.WindowText : SystemColors.GrayText };
            if (selectable)
            {
                first ??= row;
                if (current is not null && TreePath(source).SequenceEqual(current))
                {
                    preferred = row;
                }
            }
            foreach (TreeNode child in source.Nodes)
            {
                row.Nodes.Add(CopyChoice(child));
            }
            return row;
        }

        choices.Nodes.Add(CopyChoice(tree.Nodes[0]));
        if (first is null)
        {
            status.Text = "Add a controller to the plan before choosing a target.";
            return null;
        }
        choices.AfterSelect += (_, e) =>
            choose.Enabled = e.Node?.Tag is TreeNode row && accepts((JmxPlan.Node)row.Tag!);
        choices.ExpandAll();
        choices.SelectedNode = preferred ?? first;
        return dialog.ShowDialog(this) == DialogResult.OK ? choices.SelectedNode?.Tag as TreeNode : null;
    }

    private void ChooseModuleTarget(JmxPlan.Node module)
    {
        const string key = "ModuleController.node_path";
        XElement? oldPath = module.Element.Elements("collectionProp").FirstOrDefault(p => (string?)p.Attribute("name") == key);
        TreeNode? owner = tree.SelectedNode;
        TreeNode? target = ChooseTreeTarget("Module controller target",
            node => HoldsRequests(node) && !node.Type.EndsWith("ThreadGroup", StringComparison.Ordinal),
            oldPath?.Elements().Skip(1).Select(p => p.Value).ToArray());
        if (target is null || owner is null || IsAncestor(target, owner))
        {
            if (target is not null)
            {
                status.Text = "A module cannot target a controller that contains it.";
            }
            return;
        }
        string[] names = ["WorkBench", .. TreePath(target)];
        if (oldPath?.Elements().Skip(1).Select(p => p.Value).SequenceEqual(names.Skip(1)) == true)
        {
            return;
        }
        RecordEdit(new object());
        XElement replacement = JmxPlan.Property("collectionProp", key, names.Select((name, index) =>
            JmxPlan.Property("stringProp", index.ToString(CultureInfo.InvariantCulture), name)));
        if (oldPath is null)
        {
            module.Element.Add(replacement);
        }
        else
        {
            oldPath.ReplaceWith(replacement);
        }
        editor.ShowNode(module);
        MarkDirty();
    }

    private static bool IsAncestor(TreeNode ancestor, TreeNode row)
    {
        for (TreeNode? cursor = row.Parent; cursor is not null; cursor = cursor.Parent)
        {
            if (cursor == ancestor)
            {
                return true;
            }
        }
        return false;
    }

    private async Task RecordAsync(JmxPlan.Node config)
    {
        if (state != RunState.Idle || tree.SelectedNode?.Tag != config)
        {
            return;
        }
        if (!int.TryParse(config.ReadProperty("ProxyControlGui.port") ?? "8888", NumberStyles.None,
                CultureInfo.InvariantCulture, out int port) || port > 65535)
        {
            status.Text = "Enter a recorder port between 0 and 65535.";
            return;
        }
        if (!File.Exists(launcher))
        {
            SelectLauncher();
        }
        if (!File.Exists(launcher))
        {
            return;
        }
        TreeNode? row = ChooseTreeTarget("Recording target", HoldsRequests);
        if (row?.Tag is not JmxPlan.Node destination)
        {
            return;
        }
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JMeter", "LocalRunner", "recordings", Guid.NewGuid().ToString("N"));
        string input = Path.Combine(folder, "recorder.jmx");
        string output = Path.Combine(folder, "recorded.jmx");
        SetState(RunState.Recording, "Starting HTTP(S) recorder...");
        try
        {
            Directory.CreateDirectory(folder);
            JmxPlan.SaveFragment(config, input);
            using var process = new RecorderProcess(launcher!, port, output, input);
            int boundPort = await process.StartAsync();
            recorderStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            RefreshActions();
            status.Text = "Recording at 127.0.0.1:" + boundPort.ToString(CultureInfo.InvariantCulture);
            Task exited = process.WatchAsync();
            if (await Task.WhenAny(recorderStop.Task, exited) == exited)
            {
                throw new IOException(process.Failure());
            }
            recorderStop = null;
            RefreshActions();
            status.Text = "Saving recording...";
            await process.StopAsync();
            var nodes = JmxPlan.OpenFragment(output);
            if (nodes.Count != 0)
            {
                RecordEdit(new object());
                foreach (var node in nodes)
                {
                    row.Nodes.Add(MakeTreeNode(destination.Append(node)));
                }
                row.Expand();
                tree.SelectedNode = row;
                MarkDirty();
            }
            status.Text = nodes.Count == 0 ? "No requests recorded."
                : $"Imported {nodes.Count} recording item(s) into {destination.Name}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception
            or TimeoutException or XmlException or FormatException or InvalidDataException)
        {
            status.Text = ex.Message;
            MessageBox.Show(this, ex.Message + Environment.NewLine + folder, "HTTP(S) recorder",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            recorderStop = null;
            state = RunState.Idle;
            RefreshActions();
        }
    }
}
