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

using System.Xml;

namespace JMeter.LocalRunner;

internal sealed partial class RunnerWindow
{
    private readonly TreeView tree = new()
    {
        Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, HideSelection = false,
        ItemHeight = 21, Indent = 19, ShowRootLines = true, AccessibleName = "Test plan tree"
    };
    private readonly NodeEditor editor = new() { Dock = DockStyle.Fill };
    private static readonly Dictionary<string, string> TreeIconFiles = new()
    {
        ["Test Plan"] = "applications-science-3",
        ["Threads"] = "system-run-5",
        ["Logic Controllers"] = "view-list-tree-4",
        ["Samplers"] = "color-picker-grey",
        ["Config Elements"] = "preferences-system-4",
        ["Timers"] = "appointment-new-3",
        ["Assertions"] = "document-preview",
        ["Listeners"] = "office-chart-area",
        ["Pre Processors"] = "document-import-2_custom",
        ["Post Processors"] = "document-export-4_custom",
        ["Other"] = "view-pim-tasks"
    };
    private static readonly ILookup<string, (string Group, string Label, string Type, string Gui)> ElementsByType =
        JmxPlan.Elements.Concat(BuiltInEditors.Elements).ToLookup(element => element.Type, StringComparer.Ordinal);
    private readonly TabControl workspaceTabs = new() { Dock = DockStyle.Fill, Alignment = TabAlignment.Bottom };
    private readonly TabPage liveTab = new("Live");
    private readonly LiveResults liveResults = new();
    private readonly TabPage logTab = new("Log");
    private readonly RunLogView runLog = new();
    private readonly ToolStrip toolbar = new()
    {
        GripStyle = ToolStripGripStyle.Hidden, ImageScalingSize = new Size(22, 22),
        Padding = new Padding(4, 1, 4, 1), RenderMode = ToolStripRenderMode.System
    };
    private readonly ToolStripButton newPlan = Tool("New test plan", "document-new-4");
    private readonly ToolStripButton templates = Tool("Open template", "applications-office");
    private readonly ToolStripButton openPlan = Tool("Open test plan", "document-open-2");
    private readonly ToolStripButton savePlan = Tool("Save test plan", "document-save-5");
    private readonly ToolStripButton undoButton = Tool("Undo", "edit-undo-7");
    private readonly ToolStripButton redoButton = Tool("Redo", "edit-redo-7");
    private readonly ToolStripButton cutButton = Tool("Cut selected element", "edit-cut-4");
    private readonly ToolStripButton copyButton = Tool("Copy selected element", "edit-copy-4");
    private readonly ToolStripButton pasteButton = Tool("Paste test plan element", "edit-paste-4");
    private readonly ToolStripButton start = Tool("Start test", "arrow-right-3");
    private readonly ToolStripButton startWithoutTimersButton = Tool("Start without timers", "arrow-right-3-notimer");
    private readonly ToolStripButton stopNowButton = Tool("Stop test now", "road-sign-us-stop");
    private readonly ToolStripButton stop = Tool("Shutdown after current samples finish", "process-stop-7");
    private readonly ToolStripButton report = Tool("Generate report", "document-save-as-5");
    private readonly ToolStripButton results = Tool("View sample results", "run-build-clean");
    private readonly ToolStripButton openFolder = Tool("Open results folder", "document-open-2");
    private readonly ToolStripButton log = Tool("View JMeter log", "documentation");
    private readonly ToolStripMenuItem file = new("&File");
    private readonly ToolStripMenuItem edit = new("&Edit");
    private readonly ToolStripMenuItem run = new("&Run");
    private readonly ToolStripMenuItem view = new("&View");
    private readonly ToolStripMenuItem tools = new("&Tools");
    private readonly ToolStripMenuItem functionHelper = new("&Function Helper...") { ShortcutKeys = Keys.Control | Keys.Shift | Keys.F1 };
    private readonly ToolStripMenuItem schematic = new("Export Plan &Schematic...");
    private readonly ToolStripMenuItem search = new("&Search");
    private readonly ToolStripMenuItem stopNow = new("Stop &Now");
    private readonly ToolStripMenuItem startWithoutTimers = new("Start without &Timers");
    private readonly ToolStripMenuItem validatePlan = new("&Validate Plan");
    private readonly ToolStripMenuItem remoteStart = new("Start &Remote...");
    private readonly ToolStripMenuItem collectLive = new("Collect &Live Metrics") { Checked = true, CheckOnClick = true };
    private readonly ToolStripMenuItem undo = new("&Undo");
    private readonly ToolStripMenuItem redo = new("&Redo");
    private readonly ToolStripDropDownButton add = new("Add");
    private readonly ToolStripStatusLabel status = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel documentName = new();
    private readonly List<(ToolStripItem Menu, ToolStripItem Button)> menuCommands = [];
    private JmxPlan plan = JmxPlan.Create();
    private JmxPlan? savedPlan;
    private readonly List<JmxPlan> undoHistory = [];
    private readonly List<JmxPlan> redoHistory = [];
    private object? lastEdit;
    private string? planPath;
    private string? launcher = FindLauncher();
    private bool dirty;

    private void BuildWorkspace()
    {
        Font = new Font("Segoe UI", 9);
        ForeColor = SystemColors.WindowText;
        BackColor = SystemColors.Control;
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1170, 726);
        MinimumSize = new Size(750, 490);

        var menus = new MenuStrip { Font = Font, RenderMode = ToolStripRenderMode.System };
        menus.Items.AddRange([file, edit, search, run, view, tools]);
        MainMenuStrip = menus;
        toolbar.Font = Font;
        var expand = Tool("Expand all", "list-add-3");
        expand.Click += (_, _) => tree.ExpandAll();
        var collapse = Tool("Collapse all", "list-remove-3");
        collapse.Click += (_, _) => tree.CollapseAll();
        var find = Tool("Find in plan", "edit-find-7");
        find.Click += (_, _) => BeginInvoke(FindInPlan);
        toolbar.Items.AddRange([newPlan, templates, openPlan, savePlan, new ToolStripSeparator(),
            undoButton, redoButton, cutButton, copyButton, pasteButton, new ToolStripSeparator(),
            expand, collapse, add, new ToolStripSeparator(), start, startWithoutTimersButton, stopNowButton, stop,
            new ToolStripSeparator(), find, results, report, openFolder, log]);
        var footer = new StatusStrip { Font = Font, RenderMode = ToolStripRenderMode.System };
        footer.Items.AddRange([status, documentName]);
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, BackColor = SystemColors.ControlDark,
            Width = ClientSize.Width, SplitterDistance = 302, SplitterWidth = 4, Panel1MinSize = 185, Panel2MinSize = 340
        };
        split.Panel1.BackColor = Color.White;
        split.Panel2.BackColor = SystemColors.Control;
        tree.ImageList = MakeTreeIcons();
        split.Panel1.Controls.Add(tree);
        split.Panel2.Controls.Add(editor);
        var planTab = new TabPage("Plan");
        planTab.Controls.Add(split);
        liveTab.Controls.Add(liveResults);
        logTab.Controls.Add(runLog);
        workspaceTabs.TabPages.AddRange([planTab, liveTab, logTab]);
        workspaceTabs.SelectedIndexChanged += (_, _) => RefreshLogVisibility();
        Resize += (_, _) => RefreshLogVisibility();
        VisibleChanged += (_, _) => RefreshLogVisibility();
        Controls.Add(workspaceTabs);
        Controls.Add(footer);
        Controls.Add(toolbar);
        Controls.Add(menus);

        newPlan.Click += (_, _) => NewPlan();
        templates.Click += (_, _) => BeginInvoke(OpenTemplate);
        openPlan.Click += (_, _) => OpenPlan();
        savePlan.Click += (_, _) => SavePlan();
        undoButton.Click += (_, _) => RestoreEdit(undoHistory, redoHistory);
        redoButton.Click += (_, _) => RestoreEdit(redoHistory, undoHistory);
        cutButton.Click += (_, _) => CopyPlanBranch(cut: true);
        copyButton.Click += (_, _) => CopyPlanBranch(cut: false);
        pasteButton.Click += (_, _) => PastePlanBranch();
        start.Click += async (_, _) => await RunAsync();
        startWithoutTimersButton.Click += async (_, _) => await RunAsync("no-timers");
        stopNowButton.Click += async (_, _) => await StopAsync(immediate: true);
        stop.Click += async (_, _) => await StopAsync();
        report.Click += async (_, _) => await ReportAsync();
        openFolder.Click += (_, _) => OpenPath(runFolder!);
        results.Click += (_, _) => BeginInvoke(ShowResults);
        log.Click += (_, _) => workspaceTabs.SelectedTab = logTab;
        Link(file, newPlan, "&New", Keys.Control | Keys.N);
        Link(file, openPlan, "&Open...", Keys.Control | Keys.O);
        Link(file, savePlan, "&Save", Keys.Control | Keys.S);
        file.DropDownItems.Add(new ToolStripMenuItem("Save &As...", null, (_, _) => SavePlan(saveAs: true))
        {
            ShortcutKeys = Keys.Control | Keys.Shift | Keys.S
        });
        Link(file, templates, "Open &Template...", Keys.None);
        file.DropDownItems.Add("&Merge...", null, (_, _) => MergePlan());
        file.DropDownItems.Add("Import &cURL...", null, async (_, _) => await ImportCurlAsync());
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add("JMeter &engine...", null, (_, _) => SelectLauncher());
        file.DropDownItems.Add("E&xit", null, (_, _) => Close());
        Link(run, start, "&Start", Keys.Control | Keys.R);
        startWithoutTimers.Click += (_, _) => startWithoutTimersButton.PerformClick();
        validatePlan.Click += async (_, _) => await RunAsync("validate");
        remoteStart.Click += async (_, _) => await StartRemoteAsync();
        run.DropDownItems.AddRange([startWithoutTimers, validatePlan, remoteStart, new ToolStripSeparator()]);
        Link(run, stop, "&Shutdown", Keys.Control | Keys.Shift | Keys.R);
        stopNow.Click += (_, _) => stopNowButton.PerformClick();
        run.DropDownItems.Add(stopNow);
        stopRecording.Click += (_, _) => recorderStop?.TrySetResult();
        run.DropDownItems.Add(stopRecording);
        run.DropDownItems.Add(new ToolStripSeparator());
        run.DropDownItems.Add(collectLive);
        Link(search, find, "&Find in Plan...", Keys.Control | Keys.F);
        Link(view, report, "HTML &report", Keys.None);
        Link(view, results, "&Sample results", Keys.None);
        view.DropDownItems.Add("&Live metrics", null, (_, _) => workspaceTabs.SelectedTab = liveTab);
        view.DropDownItems.Add("Open results &file...", null, (_, _) => OpenResultsFile());
        Link(view, openFolder, "Results &folder", Keys.None);
        Link(view, log, "&JMeter log", Keys.None);
        view.DropDownItems.Add("Expand &All", null, (_, _) => tree.ExpandAll());
        view.DropDownItems.Add("Collapse A&ll", null, (_, _) => tree.CollapseAll());
        functionHelper.Click += (_, _) =>
        {
            if (FindSelectedLauncher() is string jarPath)
            {
                BeginInvoke(() => FunctionHelperWindow.Open(this, jarPath));
            }
        };
        schematic.Click += (_, _) => BeginInvoke(ExportSchematicAsync);
        tools.DropDownItems.AddRange([functionHelper, schematic]);

        editor.Plugins.Load(launcher, message => status.Text = message);
        FillAddMenu(add.DropDownItems);
        var context = new ContextMenuStrip();
        FillNodeMenu(edit.DropDownItems);
        FillNodeMenu(context.Items);
        edit.DropDownOpening += (_, _) =>
        {
            UpdateNodeMenu(edit.DropDownItems);
            undo.Enabled = undoHistory.Count != 0;
            redo.Enabled = redoHistory.Count != 0;
        };
        edit.DropDownItems.Add(new ToolStripSeparator());
        edit.DropDownItems.AddRange([undo, redo]);
        undo.Click += (_, _) => RestoreEdit(undoHistory, redoHistory);
        redo.Click += (_, _) => RestoreEdit(redoHistory, undoHistory);
        context.Opening += (_, _) => UpdateNodeMenu(context.Items);
        tree.ContextMenuStrip = context;
        tree.KeyDown += PlanTreeKeyDown;
        tree.AfterSelect += (_, _) =>
        {
            lastEdit = null;
            editor.ShowNode(tree.SelectedNode?.Tag as JmxPlan.Node);
            RefreshPlanTools();
        };
        tree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                tree.SelectedNode = e.Node;
            }
        };
        editor.Changing += RecordEdit;
        editor.OpenListener += node => BeginInvoke(() => OpenResultsFile(node));
        editor.ChooseModule += node => BeginInvoke(() => ChooseModuleTarget(node));
        editor.StartRecorder += node => BeginInvoke(async () => await RecordAsync(node));
        editor.Changed += () =>
        {
            if (tree.SelectedNode is TreeNode row)
            {
                UpdateTreeNode(row);
                MarkDirty();
            }
        };
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = state != RunState.Idle || !ConfirmDiscard();
                if (state != RunState.Idle)
                {
                    status.Text = "Wait for the current JMeter operation to finish.";
                }
            }
        };
        ShowPlan();
        ResetHistory();
    }

    private async void ExportSchematicAsync()
    {
        if (state != RunState.Idle || FindSelectedLauncher() is not string jarPath)
        {
            return;
        }
        SetState(RunState.Reporting, status.Text ?? "");
        try
        {
            await PlanSchematic.ShowAsync(this, plan, planPath, jarPath, message => status.Text = message);
        }
        finally
        {
            state = RunState.Idle;
            RefreshActions();
        }
    }

    private static ToolStripButton Tool(string name, string icon)
    {
        return new ToolStripButton(name)
        {
            DisplayStyle = ToolStripItemDisplayStyle.Image, AccessibleName = name,
            ToolTipText = name, Image = LoadImage("Toolbar", icon), Padding = new Padding(2)
        };
    }

    private static Bitmap LoadImage(string group, string icon)
    {
        string resource = $"{group}.{icon}.png";
        using var stream = typeof(RunnerWindow).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing JMeter image {resource}.");
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    private static ImageList MakeTreeIcons()
    {
        var icons = new ImageList { ImageSize = new Size(19, 19), ColorDepth = ColorDepth.Depth32Bit };
        foreach (var (key, file) in TreeIconFiles)
        {
            icons.Images.Add(key, LoadImage("Tree", file));
        }
        return icons;
    }

    private void RefreshPlanTools()
    {
        bool idle = state == RunState.Idle;
        undoButton.Enabled = idle && undoHistory.Count != 0;
        redoButton.Enabled = idle && redoHistory.Count != 0;
        cutButton.Enabled = copyButton.Enabled = idle && tree.SelectedNode?.Parent is not null;
        pasteButton.Enabled = idle && tree.SelectedNode is not null;
    }

    private void Link(ToolStripMenuItem menu, ToolStripItem button, string label, Keys keys)
    {
        var item = new ToolStripMenuItem(label, null, (_, _) => button.PerformClick()) { ShortcutKeys = keys };
        menu.DropDownItems.Add(item);
        menuCommands.Add((item, button));
    }

    private void FillAddMenu(ToolStripItemCollection items)
    {
        foreach (var group in JmxPlan.Elements.Concat(BuiltInEditors.Elements).GroupBy(item => item.Group))
        {
            var category = new ToolStripMenuItem(group.Key);
            foreach (var element in group)
            {
                var choice = new ToolStripMenuItem(element.Label, null,
                    (_, _) => AddNode(element.Label, element.Type, element.Gui, element.Group));
                category.DropDownItems.Add(choice);
                category.DropDownOpening += (_, _) =>
                {
                    choice.Enabled = FindParentFor(element.Group) is not null;
                };
            }
            items.Add(category);
        }
        var plugins = new ToolStripMenuItem("Plugin components");
        plugins.DropDownItems.Add("No plugin descriptors installed");
        plugins.DropDownOpening += (_, _) =>
        {
            foreach (ToolStripItem item in plugins.DropDownItems.Cast<ToolStripItem>().ToArray())
            {
                item.Dispose();
            }
            foreach (PluginEditorCatalog.Component component in editor.Plugins.Components)
            {
                plugins.DropDownItems.Add(new ToolStripMenuItem(component.Label, null,
                    (_, _) => AddNode(component.Label, component.Type, component.Gui, component.Group, component))
                {
                    Enabled = FindParentFor(component.Group) is not null
                });
            }
            if (plugins.DropDownItems.Count == 0)
            {
                plugins.DropDownItems.Add(new ToolStripMenuItem("No plugin descriptors installed") { Enabled = false });
            }
        };
        items.Add(plugins);
    }

    private static readonly HashSet<string> ControllerTypes = JmxPlan.Elements.Concat(BuiltInEditors.Elements)
        .Where(element => element.Group is "Threads" or "Logic Controllers")
        .Select(element => element.Type).ToHashSet(StringComparer.Ordinal);

    private bool HoldsRequests(JmxPlan.Node node) =>
        (ControllerTypes.Contains(node.Type) || editor.Plugins.Find(node)?.Group is "Threads" or "Logic Controllers")
        && node.Type is not ("IncludeController" or "ModuleController");

    private TreeNode? FindParentFor(string group)
    {
        if (state != RunState.Idle || tree.SelectedNode is not TreeNode selected)
        {
            return null;
        }
        if (group is "Threads" or "Test Plan")
        {
            return tree.Nodes[0];
        }
        if (group is not ("Samplers" or "Logic Controllers"))
        {
            return selected;
        }
        TreeNode? parent = selected;
        while (parent is not null && !HoldsRequests((JmxPlan.Node)parent.Tag!))
        {
            parent = parent.Parent;
        }
        return parent;
    }

    private void FillNodeMenu(ToolStripItemCollection items)
    {
        var addNode = new ToolStripMenuItem("&Add");
        FillAddMenu(addNode.DropDownItems);
        items.Add(addNode);
        items.Add("Move &up", null, (_, _) => MoveNode(up: true));
        items.Add("Move &down", null, (_, _) => MoveNode(up: false));
        items.Add("&Remove", null, (_, _) => RemoveNode());
        AddPlanTreeCommands(items);
    }

    private void UpdateNodeMenu(ToolStripItemCollection items)
    {
        items[0].Enabled = state == RunState.Idle;
        items[1].Enabled = state == RunState.Idle && tree.SelectedNode?.PrevNode is not null;
        items[2].Enabled = state == RunState.Idle && tree.SelectedNode?.NextNode is not null;
        items[3].Enabled = state == RunState.Idle && tree.SelectedNode?.Parent is not null;
        UpdatePlanTreeCommands(items);
    }

    private void AddNode(string label, string type, string gui, string group, PluginEditorCatalog.Component? component = null)
    {
        if (FindParentFor(group) is not TreeNode parent)
        {
            return;
        }
        RecordEdit(new object());
        var child = ((JmxPlan.Node)parent.Tag!).Add(label, type, gui);
        component?.Initialize(child.Element);
        var row = MakeTreeNode(child);
        parent.Nodes.Add(row);
        parent.Expand();
        tree.SelectedNode = row;
        MarkDirty();
    }

    private void MoveNode(bool up)
    {
        TreeNode? row = tree.SelectedNode;
        TreeNode? adjacent = up ? row?.PrevNode : row?.NextNode;
        if (state != RunState.Idle || row?.Parent is not TreeNode parent || adjacent is null)
        {
            return;
        }
        var selected = (JmxPlan.Node)row.Tag!;
        var sibling = (JmxPlan.Node)adjacent.Tag!;
        RecordEdit(new object());
        int target = adjacent.Index;
        if (up)
        {
            selected.MoveBefore(sibling);
        }
        else
        {
            sibling.MoveBefore(selected);
        }
        row.Remove();
        parent.Nodes.Insert(target, row);
        tree.SelectedNode = row;
        MarkDirty();
    }

    private void RemoveNode()
    {
        if (state != RunState.Idle || tree.SelectedNode is not TreeNode row || row.Parent is not TreeNode parent)
        {
            return;
        }
        if (MessageBox.Show(this, $"Remove {row.Text} and its children?", "Remove element",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        {
            return;
        }
        RecordEdit(new object());
        ((JmxPlan.Node)row.Tag!).Remove();
        row.Remove();
        tree.SelectedNode = parent;
        MarkDirty();
    }

    private static TreeNode MakeTreeNode(JmxPlan.Node node)
    {
        var row = new TreeNode { Tag = node };
        UpdateTreeNode(row);
        foreach (var child in node.Children)
        {
            row.Nodes.Add(MakeTreeNode(child));
        }
        return row;
    }

    private static void UpdateTreeNode(TreeNode row)
    {
        var node = (JmxPlan.Node)row.Tag!;
        row.Text = node.Name;
        row.ForeColor = node.Enabled ? SystemColors.WindowText : SystemColors.GrayText;
        string? gui = (string?)node.Element.Attribute("guiclass");
        var elements = ElementsByType[node.Type];
        string? group = node.Type == "TestPlan" ? "Test Plan"
            : elements.FirstOrDefault(element => element.Gui == gui).Group ?? elements.FirstOrDefault().Group;
        row.ImageKey = row.SelectedImageKey = group is not null && TreeIconFiles.ContainsKey(group) ? group : "Other";
    }

    private void ShowPlan(TreeNode? root = null)
    {
        root ??= MakeTreeNode(plan.Root);
        tree.Nodes.Clear();
        tree.Nodes.Add(root);
        root.Expand();
        foreach (TreeNode child in root.Nodes)
        {
            if (((JmxPlan.Node)child.Tag!).Type.EndsWith("ThreadGroup", StringComparison.Ordinal))
            {
                child.Expand();
            }
        }
        tree.SelectedNode = root;
        editor.ShowNode(plan.Root);
    }

    private void RecordEdit(object editSource)
    {
        if (ReferenceEquals(lastEdit, editSource))
        {
            return;
        }
        const int historyLimit = 24;
        if (undoHistory.Count == historyLimit)
        {
            undoHistory.RemoveAt(0);
        }
        undoHistory.Add(plan.Copy());
        redoHistory.Clear();
        lastEdit = editSource;
    }

    private void RestoreEdit(List<JmxPlan> history, List<JmxPlan> other)
    {
        if (history.Count == 0)
        {
            return;
        }
        var selected = tree.SelectedNode;
        var path = new Stack<int>();
        while (selected?.Parent is not null)
        {
            path.Push(selected.Index);
            selected = selected.Parent;
        }
        other.Add(plan);
        plan = history[^1];
        history.RemoveAt(history.Count - 1);
        ShowPlan();
        var target = tree.Nodes[0];
        foreach (int index in path)
        {
            if (index >= target.Nodes.Count)
            {
                break;
            }
            target = target.Nodes[index];
        }
        tree.SelectedNode = target;
        target.EnsureVisible();
        dirty = savedPlan is null || !plan.Matches(savedPlan);
        UpdateTitle();
    }

    private void ResetHistory()
    {
        undoHistory.Clear();
        redoHistory.Clear();
        lastEdit = null;
        savedPlan = plan.Copy();
        dirty = false;
        UpdateTitle();
    }

    private void MarkDirty()
    {
        dirty = true;
        UpdateTitle();
    }

    private void UpdateTitle()
    {
        string name = planPath is null ? "Untitled.jmx" : Path.GetFileName(planPath);
        Text = $"{name}{(dirty ? " *" : "")} - Apache JMeter Local Runner";
        documentName.Text = name;
        RefreshPlanTools();
    }

    private void NewPlan()
    {
        if (ConfirmDiscard())
        {
            plan = JmxPlan.Create();
            planPath = null;
            ShowPlan();
            ResetHistory();
            status.Text = "Ready";
        }
    }

    private void OpenPlan()
    {
        if (!ConfirmDiscard())
        {
            return;
        }
        using var dialog = new OpenFileDialog { Filter = "JMeter test plan (*.jmx)|*.jmx", CheckFileExists = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            LoadPlan(dialog.FileName);
        }
    }

    private void OpenTemplate()
    {
        if (!ConfirmDiscard())
        {
            return;
        }
        string? bin = Path.GetDirectoryName(launcher);
        using var dialog = new OpenFileDialog
        {
            Filter = "JMeter template (*.jmx)|*.jmx",
            InitialDirectory = bin is null ? "" : Path.Combine(bin, "templates")
        };
        if (dialog.ShowDialog(this) == DialogResult.OK && LoadPlan(dialog.FileName))
        {
            planPath = null;
            savedPlan = null;
            MarkDirty();
        }
    }

    private void MergePlan()
    {
        using var dialog = new OpenFileDialog { Filter = "JMeter test plan (*.jmx)|*.jmx" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        try
        {
            var source = JmxPlan.Open(dialog.FileName);
            _ = MakeTreeNode(source.Root);
            RecordEdit(new object());
            plan.Merge(source);
            ShowPlan();
            MarkDirty();
            status.Text = "Merged plan";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException
            or InvalidOperationException or InvalidDataException or FormatException)
        {
            MessageBox.Show(this, ex.Message, "Could not merge test plan", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void FindInPlan()
    {
        using var dialog = new Form
        {
            Text = "Find in Plan", ClientSize = new Size(460, 360), MinimumSize = new Size(380, 260),
            StartPosition = FormStartPosition.CenterParent, Font = Font
        };
        var query = new TextBox { Dock = DockStyle.Top, AccessibleName = "Search text" };
        var matches = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Matching elements" };
        var go = new Button { Text = "Go to Element", Dock = DockStyle.Bottom, Enabled = false };
        TreeNode[] nodes = Descendants(tree.Nodes).ToArray();
        query.TextChanged += (_, _) =>
        {
            matches.Items.Clear();
            if (query.Text.Length != 0)
            {
                matches.Items.AddRange(nodes.Where(node => node.Text.Contains(query.Text, StringComparison.OrdinalIgnoreCase)
                    || ((JmxPlan.Node)node.Tag!).Type.Contains(query.Text, StringComparison.OrdinalIgnoreCase)).ToArray());
            }
            if (matches.Items.Count != 0)
            {
                matches.SelectedIndex = 0;
            }
        };
        matches.Format += (_, e) => e.Value = ((TreeNode)e.ListItem!).FullPath;
        matches.FormattingEnabled = true;
        matches.SelectedIndexChanged += (_, _) => go.Enabled = matches.SelectedIndex >= 0;
        go.Click += (_, _) =>
        {
            if (matches.SelectedItem is TreeNode target)
            {
                tree.SelectedNode = target;
                target.EnsureVisible();
                dialog.Close();
            }
        };
        matches.DoubleClick += (_, _) => go.PerformClick();
        dialog.AcceptButton = go;
        dialog.Controls.Add(matches);
        dialog.Controls.Add(go);
        dialog.Controls.Add(query);
        dialog.ShowDialog(this);
    }

    private static IEnumerable<TreeNode> Descendants(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            yield return node;
            foreach (TreeNode child in Descendants(node.Nodes))
            {
                yield return child;
            }
        }
    }

    private bool LoadPlan(string path)
    {
        try
        {
            var opened = JmxPlan.Open(path);
            TreeNode root = MakeTreeNode(opened.Root);
            plan = opened;
            planPath = path;
            ShowPlan(root);
            ResetHistory();
            RememberPlan(path);
            status.Text = "Ready";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException
            or InvalidDataException or ArgumentException or FormatException)
        {
            status.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "Could not open test plan", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private bool SavePlan(bool saveAs = false)
    {
        string? path = planPath;
        if (path is null || saveAs)
        {
            using var dialog = new SaveFileDialog
            {
                Filter = "JMeter test plan (*.jmx)|*.jmx", DefaultExt = "jmx",
                FileName = path is null ? "Test Plan.jmx" : Path.GetFileName(path)
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return false;
            }
            path = dialog.FileName;
        }
        try
        {
            plan.Save(path);
            planPath = path;
            savedPlan = plan.Copy();
            lastEdit = null;
            dirty = false;
            UpdateTitle();
            RememberPlan(path);
            status.Text = "Saved";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "Could not save test plan", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private static void RememberPlan(string path)
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "JMeter", "LocalRunner");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "recent-plan.txt"), Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private bool ConfirmDiscard()
    {
        if (!dirty)
        {
            return true;
        }
        return MessageBox.Show(this, "Save changes to the test plan?", "Unsaved changes",
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question) switch
        {
            DialogResult.Yes => SavePlan(),
            DialogResult.No => true,
            _ => false
        };
    }

    private void SelectLauncher()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "JMeter launcher (ApacheJMeter.jar)|ApacheJMeter.jar", FileName = launcher, CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            launcher = dialog.FileName;
            status.Text = "JMeter engine selected";
            editor.Plugins.Load(launcher, message => status.Text = message);
            editor.ShowNode(tree.SelectedNode?.Tag as JmxPlan.Node);
        }
    }

    private async Task StartRemoteAsync()
    {
        using var dialog = new Form
        {
            Text = "Start Remote", ClientSize = new Size(500, 165), FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent, Font = Font
        };
        var form = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1 };
        form.Controls.Add(new Label { Text = "Hosts (blank uses configured remote hosts)", AutoSize = true });
        var hosts = new TextBox { Dock = DockStyle.Top, AccessibleName = "Remote hosts" };
        var exit = new CheckBox { Text = "Exit remote engines after the test", AutoSize = true };
        form.Controls.Add(hosts);
        form.Controls.Add(exit);
        var actions = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill
        };
        var submit = new Button { Text = "Start", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        actions.Controls.AddRange([cancel, submit]);
        form.Controls.Add(actions);
        dialog.Controls.Add(form);
        dialog.AcceptButton = submit;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            string endpoints = string.Join(",", hosts.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            await RunAsync(remote: new JMeterProcess.RemoteRun(endpoints, exit.Checked));
        }
    }

    private void RefreshLogVisibility() =>
        runLog.SetActive(Visible && WindowState != FormWindowState.Minimized && workspaceTabs.SelectedTab == logTab);

    private void ShowResults()
    {
        if (state == RunState.Idle && runFolder is not null)
        {
            ResultViewer.Show(this, Path.Combine(runFolder, "results.jtl"));
        }
    }

    private void OpenResultsFile(JmxPlan.Node? listener = null)
    {
        if (state != RunState.Idle)
        {
            return;
        }
        string? path = listener?.ReadProperty("filename");
        if (!string.IsNullOrWhiteSpace(path))
        {
            path = path.StartsWith("~/", StringComparison.Ordinal) && planPath is not null
                ? Path.Combine(Path.GetDirectoryName(planPath)!, path[2..])
                : Path.Combine(launcher is null ? AppContext.BaseDirectory : Path.GetDirectoryName(launcher)!, path);
        }
        if (!File.Exists(path))
        {
            using var dialog = new OpenFileDialog { Filter = "JMeter results (*.jtl;*.csv;*.xml)|*.jtl;*.csv;*.xml|All files (*.*)|*.*" };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }
            path = dialog.FileName;
        }
        bool errors = listener?.ReadProperty("ResultCollector.error_logging") == "true";
        bool successes = listener?.ReadProperty("ResultCollector.success_only_logging") == "true";
        ResultViewer.Show(this, path!, (string?)listener?.Element.Attribute("guiclass"),
            listener?.ReadProperty("useGroupName") == "true", (errors, successes) switch
            {
                (true, false) => "failure",
                (false, true) => "success",
                _ => null
            });
    }
}
