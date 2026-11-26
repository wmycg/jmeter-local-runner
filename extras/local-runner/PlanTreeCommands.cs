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

using System.Globalization;
using System.Runtime.InteropServices;
using System.Xml;
using System.Xml.Linq;

namespace JMeter.LocalRunner;

internal sealed partial class RunnerWindow
{
    private const string PlanBranchFormat = "JMeter.LocalRunner.Branch";
    private const string ModulePathProperty = "ModuleController.node_path";
    private static readonly (string Label, string Shortcut, Action<RunnerWindow> Invoke)[] PlanTreeCommands =
    [
        ("Cu&t", "Ctrl+X", window => window.CopyPlanBranch(cut: true)),
        ("&Copy", "Ctrl+C", window => window.CopyPlanBranch(cut: false)),
        ("&Paste", "Ctrl+V", window => window.PastePlanBranch()),
        ("&Duplicate", "Ctrl+D", window => window.DuplicatePlanBranch()),
        ("Save Selection as &JMX...", "", window => window.SavePlanBranch(asTestFragment: false)),
        ("Save as Test &Fragment...", "", window => window.SavePlanBranch(asTestFragment: true))
    ];
    private (JmxPlan Plan, string Id)? cutBranch;

    private void AddPlanTreeCommands(ToolStripItemCollection items)
    {
        items.Add(new ToolStripSeparator());
        foreach (var (label, shortcut, invoke) in PlanTreeCommands)
        {
            items.Add(new ToolStripMenuItem(label, null, (_, _) => invoke(this))
            {
                Name = label,
                ShortcutKeyDisplayString = shortcut,
                ShowShortcutKeys = shortcut.Length != 0
            });
        }
    }

    private void UpdatePlanTreeCommands(ToolStripItemCollection items)
    {
        bool idle = state == RunState.Idle;
        bool hasBranch = idle && tree.SelectedNode?.Parent is not null;
        items["Cu&t"]!.Enabled = hasBranch;
        items["&Copy"]!.Enabled = hasBranch;
        items["&Paste"]!.Enabled = idle && tree.SelectedNode is not null && HasPlanBranch();
        items["&Duplicate"]!.Enabled = hasBranch;
        items["Save Selection as &JMX..."]!.Enabled = idle && tree.SelectedNode is not null;
        items["Save as Test &Fragment..."]!.Enabled = idle && CanSaveAsTestFragment(tree.SelectedNode);
    }

    private void PlanTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (state != RunState.Idle || e.Modifiers != Keys.Control)
        {
            return;
        }
        switch (e.KeyCode)
        {
            case Keys.X:
                CopyPlanBranch(cut: true);
                break;
            case Keys.C:
                CopyPlanBranch(cut: false);
                break;
            case Keys.V:
                PastePlanBranch();
                break;
            case Keys.D:
                DuplicatePlanBranch();
                break;
            default:
                return;
        }
        e.SuppressKeyPress = true;
    }

    private static bool HasPlanBranch()
    {
        try
        {
            return Clipboard.ContainsData(PlanBranchFormat);
        }
        catch (ExternalException)
        {
            return false;
        }
    }

    private void CopyPlanBranch(bool cut)
    {
        if (state != RunState.Idle || tree.SelectedNode is not TreeNode row || row.Parent is not TreeNode parent)
        {
            return;
        }
        var branch = (JmxPlan.Node)row.Tag!;
        string id = Guid.NewGuid().ToString("N");
        string[] sourcePath = TreePath(row);
        var clipboard = new XElement("jmeterBranch", new XAttribute("id", id),
            new XElement("source", sourcePath.Select(name => new XElement("name", name))), branch.CopyBranch());
        try
        {
            Clipboard.SetData(PlanBranchFormat, clipboard.ToString(SaveOptions.DisableFormatting));
        }
        catch (ExternalException ex)
        {
            status.Text = ex.Message;
            return;
        }

        cutBranch = cut ? (plan, id) : null;
        if (cut)
        {
            RecordEdit(new object());
            branch.Remove();
            row.Remove();
            tree.SelectedNode = parent;
            MarkDirty();
        }
        status.Text = cut ? $"Cut {branch.Name}" : $"Copied {branch.Name}";
    }

    private void PastePlanBranch()
    {
        if (state != RunState.Idle || tree.SelectedNode is not TreeNode parent)
        {
            return;
        }
        try
        {
            if (Clipboard.GetData(PlanBranchFormat) is not string text)
            {
                status.Text = "No JMeter branch is on the clipboard.";
                return;
            }
            using var reader = XmlReader.Create(new StringReader(text),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            XElement clipboard = XElement.Load(reader, LoadOptions.PreserveWhitespace);
            string[] sourcePath = clipboard.Element("source")?.Elements("name").Select(name => name.Value).ToArray() ?? [];
            if (clipboard.Name != "jmeterBranch" || sourcePath.Length < 2 || clipboard.Element("hashTree") is not XElement content)
            {
                throw new InvalidDataException("The clipboard does not contain a JMeter branch.");
            }
            JmxPlan.Node branch = JmxPlan.ReadBranch(content);
            if (!CanPasteUnder(branch, (JmxPlan.Node)parent.Tag!))
            {
                status.Text = $"Select a parent that can contain {branch.Name}.";
                return;
            }
            bool move = cutBranch is { } pending && pending.Plan == plan
                && pending.Id == (string?)clipboard.Attribute("id") && !TreePathExists(sourcePath);
            InsertPlanBranch(branch, parent, sourcePath, move);
            if (move)
            {
                cutBranch = null;
            }
            status.Text = $"Pasted {branch.Name}";
        }
        catch (Exception ex) when (ex is ExternalException or XmlException or InvalidDataException
            or InvalidOperationException or FormatException)
        {
            status.Text = ex.Message;
        }
    }

    private void DuplicatePlanBranch()
    {
        if (state != RunState.Idle || tree.SelectedNode is not TreeNode row || row.Parent is not TreeNode parent)
        {
            return;
        }
        var original = (JmxPlan.Node)row.Tag!;
        JmxPlan.Node copy = JmxPlan.ReadBranch(original.CopyBranch());
        TreeNode? next = row.NextNode;
        InsertPlanBranch(copy, parent, TreePath(row), move: false, next);
        status.Text = $"Duplicated {original.Name}";
    }

    private void InsertPlanBranch(JmxPlan.Node branch, TreeNode parent, string[] sourcePath, bool move, TreeNode? next = null)
    {
        var parentNode = (JmxPlan.Node)parent.Tag!;
        string name = branch.Name;
        for (int copy = 1; parent.Nodes.Cast<TreeNode>().Any(child => child.Text == name); copy++)
        {
            name = copy == 1 ? $"{branch.Name} Copy" : $"{branch.Name} Copy {copy}";
        }
        if (name != branch.Name)
        {
            branch.Element.SetAttributeValue("testname", name);
        }
        string[] destinationPath = [..TreePath(parent), name];

        RecordEdit(new object());
        if (move)
        {
            RewriteModulePaths(Descendants(tree.Nodes).Select(row => (JmxPlan.Node)row.Tag!), sourcePath, destinationPath);
        }
        JmxPlan.Node inserted = parentNode.Append(branch);
        RewriteModulePaths(BranchNodes(inserted), sourcePath, destinationPath);
        TreeNode insertedRow = MakeTreeNode(inserted);
        if (next is null)
        {
            parent.Nodes.Add(insertedRow);
        }
        else
        {
            inserted.MoveBefore((JmxPlan.Node)next.Tag!);
            parent.Nodes.Insert(next.Index, insertedRow);
        }
        parent.Expand();
        tree.SelectedNode = insertedRow;
        MarkDirty();
    }

    private static IEnumerable<JmxPlan.Node> BranchNodes(JmxPlan.Node root)
    {
        yield return root;
        foreach (JmxPlan.Node child in root.Children.SelectMany(BranchNodes))
        {
            yield return child;
        }
    }

    private bool TreePathExists(string[] path) =>
        Descendants(tree.Nodes).Any(row => row.Text == path[^1] && TreePath(row).SequenceEqual(path));

    private static void RewriteModulePaths(IEnumerable<JmxPlan.Node> nodes, string[] source, string[] destination)
    {
        if (source.SequenceEqual(destination))
        {
            return;
        }
        foreach (JmxPlan.Node node in nodes)
        {
            if (node.Type != "ModuleController")
            {
                continue;
            }
            XElement? property = node.Element.Elements("collectionProp")
                .FirstOrDefault(element => (string?)element.Attribute("name") == ModulePathProperty);
            string[]? path = property?.Elements("stringProp").Select(part => part.Value).ToArray();
            if (path is null || !path.Skip(1).Take(source.Length).SequenceEqual(source))
            {
                continue;
            }
            string[] rewrittenPath = [path[0], ..destination, ..path.Skip(1 + source.Length)];
            property!.ReplaceNodes(rewrittenPath.Select((part, index) => JmxPlan.Property("stringProp",
                index.ToString(CultureInfo.InvariantCulture), part)));
        }
    }

    private bool CanPasteUnder(JmxPlan.Node branch, JmxPlan.Node parent)
    {
        string? group = ComponentGroup(branch);
        if (branch.Type == "TestPlan")
        {
            return false;
        }
        if (branch.Type is "TestFragmentController" or "ProxyControl" || group is "Threads" or "Test Plan")
        {
            return parent.Type == "TestPlan" || branch.Type == "ProxyControl" && parent.Type == "TestFragmentController";
        }
        bool executable = group is "Samplers" or "Logic Controllers";
        if (parent.Type == "TestPlan")
        {
            return !executable;
        }
        if (HoldsRequests(parent) || ComponentGroup(parent) is "Logic Controllers" or "Threads")
        {
            return parent.Type is not ("IncludeController" or "ModuleController");
        }
        return ComponentGroup(parent) == "Samplers" && !executable;
    }

    private string? ComponentGroup(JmxPlan.Node node) =>
        editor.Plugins.Find(node)?.Group
        ?? JmxPlan.Elements.Concat(BuiltInEditors.Elements).FirstOrDefault(entry => entry.Type == node.Type).Group
        ?? (node.Type.EndsWith("ThreadGroup", StringComparison.Ordinal) ? "Threads"
            : node.Type.EndsWith("Controller", StringComparison.Ordinal) ? "Logic Controllers"
            : node.Type.EndsWith("Sampler", StringComparison.Ordinal) ? "Samplers" : null);

    private bool CanSaveAsTestFragment(TreeNode? row) =>
        row?.Parent is not null && row.Tag is JmxPlan.Node node && ComponentGroup(node) != "Threads";

    private void SavePlanBranch(bool asTestFragment)
    {
        TreeNode? row = tree.SelectedNode;
        if (state != RunState.Idle || row?.Tag is not JmxPlan.Node branch || asTestFragment && !CanSaveAsTestFragment(row))
        {
            return;
        }
        string name = string.Concat(branch.Name.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
        using var dialog = new SaveFileDialog
        {
            Filter = "JMeter test plan (*.jmx)|*.jmx",
            DefaultExt = "jmx",
            FileName = name.Length == 0 ? "fragment.jmx" : name + ".jmx"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        try
        {
            JmxPlan.SaveFragment(branch, dialog.FileName, asTestFragment);
            status.Text = $"Saved {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            status.Text = ex.Message;
        }
    }
}
