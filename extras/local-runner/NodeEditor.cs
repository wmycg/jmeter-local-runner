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
using System.Xml.Linq;

namespace JMeter.LocalRunner;

internal sealed partial class NodeEditor : UserControl
{
    private readonly TableLayoutPanel fields = FieldTable();
    private readonly Panel scroll = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10, 1, 12, 9) };
    private readonly TabControl httpTabs = new() { AccessibleName = "HTTP request settings", Dock = DockStyle.Fill, Visible = false };
    private readonly Label title = new()
    {
        Dock = DockStyle.Fill, AutoEllipsis = true, Font = new Font("Segoe UI", 14),
        ForeColor = SystemColors.ControlText, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty
    };
    private readonly Button xml = new() { Text = "Edit JMX...", AutoSize = true, Anchor = AnchorStyles.Right };
    private TableLayoutPanel activeFields;
    private JmxPlan.Node? current;
    private string? lastSection;

    internal event Action<object>? Changing;
    internal event Action? Changed;
    internal event Action<JmxPlan.Node>? OpenListener;
    internal event Action<JmxPlan.Node>? ChooseModule;
    internal event Action<JmxPlan.Node>? StartRecorder;
    internal PluginEditorCatalog Plugins { get; } = new();

    internal NodeEditor()
    {
        activeFields = fields;
        BackColor = SystemColors.Control;
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top, Height = 39, ColumnCount = 2, RowCount = 1, Padding = new Padding(10, 4, 9, 1)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        header.Controls.Add(title, 0, 0);
        header.Controls.Add(xml, 1, 0);
        scroll.Controls.Add(fields);
        Controls.Add(httpTabs);
        Controls.Add(scroll);
        Controls.Add(header);
        xml.Click += (_, _) => EditXml();
    }

    internal void ShowNode(JmxPlan.Node? node)
    {
        current = node;
        string? gui = ((string?)node?.Element.Attribute("guiclass"))?.Split('.').Last();
        PluginEditorCatalog.Component? plugin = node is null ? null : Plugins.Find(node);
        title.Text = node is null ? "" : plugin?.Label ?? ComponentLabel(node.Type, gui);
        xml.Enabled = node is not null;
        SuspendLayout();
        fields.SuspendLayout();
        while (fields.Controls.Count != 0)
        {
            fields.Controls[0].Dispose();
        }
        fields.RowStyles.Clear();
        fields.RowCount = 0;
        try
        {
            bool http = gui == "HttpDefaultsGui" || node?.Type == "HTTPSamplerProxy";
            ConfigureFieldArea(http);
            if (node is null)
            {
                return;
            }
            TextField("Name", (string?)node.Element.Attribute("testname") ?? "", value =>
            {
                node.Element.SetAttributeValue("testname", value);
                Changed?.Invoke();
            });
            Value(node.Element, "Comments", "TestPlan.comments", multiline: true);
            Flag("Enabled", node.Enabled, value => node.Element.SetAttributeValue("enabled", value));
            string editorType = gui == "HttpDefaultsGui" ? gui : node.Type;
            var shown = new HashSet<string>(StringComparer.Ordinal) { "TestPlan.comments" };
            if (http)
            {
                BuildHttpFields(node, editorType, shown);
            }
            else
            {
                BuildComponentFields(node, editorType, plugin, shown);
            }
            AddWorkspaceFields(node, shown);
            var extra = node.Element.Elements().Where(prop => !prop.HasElements && prop.Attribute("name") is not null
                && prop.Name.LocalName is "stringProp" or "boolProp" or "intProp" or "longProp" or "doubleProp"
                && !shown.Contains((string)prop.Attribute("name")!)).ToArray();
            if (extra.Length != 0)
            {
                Section("Additional properties");
                foreach (XElement prop in extra)
                {
                    string name = (string)prop.Attribute("name")!;
                    Value(node.Element, name, name, prop.Name.LocalName);
                }
            }
        }
        finally
        {
            fields.ResumeLayout();
            ResumeLayout();
        }
    }

    private static TableLayoutPanel FieldTable()
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 158));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return table;
    }

    private void ConfigureFieldArea(bool http)
    {
        SelectFields(fields);
        while (httpTabs.TabPages.Count > 0)
        {
            httpTabs.TabPages[0].Dispose();
        }
        scroll.Dock = http ? DockStyle.Top : DockStyle.Fill;
        scroll.AutoScroll = !http;
        scroll.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        scroll.AutoSize = http;
        httpTabs.Visible = http;
    }

    private TableLayoutPanel AddHttpPage(string label)
    {
        var page = new TabPage(label) { BackColor = SystemColors.Control };
        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(9, 3, 11, 9) };
        TableLayoutPanel table = FieldTable();
        body.Controls.Add(table);
        page.Controls.Add(body);
        httpTabs.TabPages.Add(page);
        return table;
    }

    private void SelectFields(TableLayoutPanel table)
    {
        activeFields = table;
        lastSection = null;
    }

    private void BuildHttpFields(JmxPlan.Node node, string editorType, HashSet<string> shown)
    {
        TableLayoutPanel basic = AddHttpPage("Basic");
        TableLayoutPanel advanced = AddHttpPage("Advanced");
        var options = Options(editorType);
        SelectFields(basic);
        Section("Web Server");
        AddHttpRow(node.Element, options[..3], shown, 66, 56);
        Section("HTTP Request");
        int next = editorType == "HttpDefaultsGui" ? 5 : 6;
        AddHttpRow(node.Element, options[3..next], shown, 74, 88);
        foreach (var item in options[next..^2])
        {
            AddOption(node.Element, item, shown);
        }
        SelectFields(advanced);
        Section("Timeouts");
        foreach (var item in options[^2..])
        {
            AddOption(node.Element, item, shown);
        }
        BuiltInEditors.AddFields(node, shown, label =>
        {
            // The built-in HTTP editor emits its advanced properties before its request-data control.
            SelectFields(label == "Request data" ? basic : advanced);
            Section(label);
        }, AddField, key => Changing?.Invoke(key), () => Changed?.Invoke());
        SelectFields(advanced);
    }

    private void AddHttpRow(XElement element, (string Label, string Key, string Tag, string Default)[] options,
        HashSet<string> shown, int firstWidth, int lastWidth)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = options.Length * 2, RowCount = 1, Margin = Padding.Empty
        };
        int flexible = options.Length == 3 ? 1 : 0;
        for (int index = 0; index < options.Length; index++)
        {
            var item = options[index];
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(index == flexible ? new ColumnStyle(SizeType.Percent, 100)
                : new ColumnStyle(SizeType.Absolute, index == 0 ? firstWidth : lastWidth));
            row.Controls.Add(new Label
            {
                Text = item.Label, AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = new Padding(index == 0 ? 0 : 8, 0, 5, 0)
            }, index * 2, 0);
            shown.Add(item.Key);
            row.Controls.Add(CreateTextField(item.Label, Find(element, item.Key)?.Value ?? item.Default, value =>
            {
                Write(element, item.Key, item.Tag, value);
                Changed?.Invoke();
            }, multiline: false), index * 2 + 1, 0);
        }
        AddFullWidth(row);
    }

    private void BuildComponentFields(JmxPlan.Node node, string editorType, PluginEditorCatalog.Component? plugin,
        HashSet<string> shown)
    {
        foreach (var item in Options(editorType))
        {
            Section("Configuration");
            AddOption(node.Element, item, shown);
        }
        if (node.Type == "ThreadGroup" && Find(node.Element, "ThreadGroup.main_controller") is XElement controller)
        {
            Value(controller, "Loop count", "LoopController.loops", initial: "1");
        }
        AddCollections(node);
        if (plugin is not null)
        {
            BuiltInEditors.AddPluginFields(node, plugin, shown, Section, AddField, key => Changing?.Invoke(key), () => Changed?.Invoke());
        }
        else
        {
            BuiltInEditors.AddFields(node, shown, Section, AddField, key => Changing?.Invoke(key), () => Changed?.Invoke());
        }
    }

    private void AddOption(XElement element, (string Label, string Key, string Tag, string Default) item, HashSet<string> shown)
    {
        shown.Add(item.Key);
        if (item.Tag == "boolProp")
        {
            XElement? prop = Find(element, item.Key);
            if (prop is null || (prop.Name.LocalName == "boolProp" && bool.TryParse(prop.Value, out _)))
            {
                Flag(item.Label, (bool?)prop ?? item.Default == "true",
                    value => Write(element, item.Key, "boolProp", value ? "true" : "false"));
                return;
            }
        }
        Value(element, item.Label, item.Key, item.Tag, item.Default);
    }

    private static string ComponentLabel(string type, string? gui)
    {
        string name = type.Split('.').Last();
        if (name == "TestPlan")
        {
            return "Test Plan";
        }
        return JmxPlan.Elements.Concat(BuiltInEditors.Elements)
            .FirstOrDefault(component => component.Type == name && component.Gui == gui).Label ?? name;
    }

    private void AddCollections(JmxPlan.Node node)
    {
        XElement element = node.Element;
        switch (node.Type)
        {
            case "HeaderManager":
                Collection("Headers", element, "HeaderManager.headers", "Header", "Header.name", "Header.value");
                break;
            case "Arguments":
                Collection("Variables", element, "Arguments.arguments", "Argument", "Argument.name", "Argument.value");
                break;
            case "TestPlan":
                if (Find(element, "TestPlan.user_defined_variables") is XElement variables)
                {
                    Collection("Variables", variables, "Arguments.arguments", "Argument", "Argument.name", "Argument.value");
                }
                break;
        }
    }

    private void AddWorkspaceFields(JmxPlan.Node node, HashSet<string> shown)
    {
        XElement element = node.Element;
        switch (node.Type)
        {
            case "ModuleController":
                Section("Module");
                string[] path = Find(element, "ModuleController.node_path")?.Elements().Select(p => p.Value).ToArray() ?? [];
                AddField("Target controller", new Label
                {
                    Text = string.Join(" / ", path.Skip(1)), AutoSize = true, Dock = DockStyle.Top
                });
                ActionField("Choose target...", () => ChooseModule?.Invoke(node));
                break;
            case "ResultCollector":
                Section("Results");
                Value(element, "Results file", "filename");
                shown.Add("filename");
                foreach (var (label, key) in new[] { ("Errors only", "ResultCollector.error_logging"), ("Successes only", "ResultCollector.success_only_logging") })
                {
                    shown.Add(key);
                    Flag(label, (string?) Find(element, key) == "true",
                        value => Write(element, key, "boolProp", value ? "true" : "false"));
                }
                shown.Add("useGroupName");
                Flag("Include thread group", (string?)Find(element, "useGroupName") is "true" or "1",
                    value => Write(element, "useGroupName", "boolProp", value ? "true" : "false"));
                ActionField("Result save options...", () => BeginInvoke(() => ConfigureResultSaveOptions(element)));
                ActionField("Open results...", () => OpenListener?.Invoke(node));
                break;
            case "ProxyControl":
                Section("Recorder");
                foreach (var (label, key, defaultValue) in RecorderText)
                {
                    string property = "ProxyControlGui." + key;
                    shown.Add(property);
                    Value(element, label, property, initial: defaultValue);
                }
                foreach (var (label, key, defaultValue) in RecorderFlags)
                {
                    string property = "ProxyControlGui." + key;
                    shown.Add(property);
                    Flag(label, ((string?) Find(element, property) ?? defaultValue) == "true",
                        value => Write(element, property, "boolProp", value ? "true" : "false"));
                }
                AddRecorderChoice(element, shown, "Grouping", "grouping_mode", "intProp",
                    ["Do not group", "Add separators", "Simple controllers", "First request only", "Transaction controllers"]);
                AddRecorderChoice(element, shown, "Sampler naming", "proxy_http_sampler_naming_mode", "intProp",
                    ["Prefix", "Transaction name", "Suffix", "Use format string"]);
                AddRecorderPatterns(element, "URL patterns to include", "ProxyControlGui.include_list");
                AddRecorderPatterns(element, "URL patterns to exclude", "ProxyControlGui.exclude_list");
                ActionField("Start recording...", () => StartRecorder?.Invoke(node));
                break;
        }
    }

    private static readonly (string Label, string Key, string Default)[] RecorderText =
    [
        ("Port (0 for automatic)", "port", "8888"),
        ("HTTPS domains", "domains", ""),
        ("Content types to include", "content_type_include", ""),
        ("Content types to exclude", "content_type_exclude", ""),
        ("Sampler implementation", "sampler_type_name", ""),
        ("Sampler name prefix", "proxy_prefix_http_sampler_name", ""),
        ("Sampler name format", "proxy_http_sampler_format", ""),
        ("Pause between groups (ms)", "proxy_pause_http_sampler", ""),
        ("Default encoding", "default_encoding", "")
    ];

    private static readonly (string Label, string Key, string Default)[] RecorderFlags =
    [
        ("Capture HTTP headers", "capture_http_headers", "true"),
        ("Add assertions", "add_assertion", "false"),
        ("Redirect automatically", "sampler_redirect_automatically", "false"),
        ("Follow redirects", "sampler_follow_redirects", "true"),
        ("Use keep-alive", "use_keepalive", "true"),
        ("Retrieve embedded resources", "sampler_download_images", "false"),
        ("Detect GraphQL requests", "detect_graphql_request", "false"),
        ("Use regex matching for variables", "regex_match", "false"),
        ("Notify listeners of filtered samples", "notify_child_sl_filtered", "false")
    ];

    private void AddRecorderChoice(XElement element, HashSet<string> shown, string label, string key, string tag,
        string[] options)
    {
        string property = "ProxyControlGui." + key;
        shown.Add(property);
        var input = new ComboBox { AccessibleName = label, Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        input.Items.AddRange(options);
        input.SelectedIndex = int.TryParse(Find(element, property)?.Value, out int selected)
            && selected >= 0 && selected < options.Length ? selected : 0;
        input.SelectedIndexChanged += (_, _) =>
        {
            Changing?.Invoke(new object());
            Write(element, property, tag, input.SelectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Changed?.Invoke();
        };
        AddField(label, input);
    }

    private void AddRecorderPatterns(XElement element, string label, string key)
    {
        TextField(label, string.Join(Environment.NewLine, Find(element, key)?.Elements().Select(p => p.Value) ?? []), value =>
        {
            XElement collection = Find(element, key) ?? JmxPlan.Property("collectionProp", key, null);
            if (collection.Parent is null)
            {
                element.Add(collection);
            }
            collection.ReplaceNodes(value.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries)
                .Select((line, index) => JmxPlan.Property("stringProp", index.ToString(System.Globalization.CultureInfo.InvariantCulture), line)));
            Changed?.Invoke();
        }, multiline: true);
    }

    private void ActionField(string label, Action action)
    {
        var input = new Button { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
        input.Click += (_, _) => action();
        AddField("", input);
    }

    private void Collection(string label, XElement parent, string key, string entryType, string nameKey, string valueKey)
    {
        Section(label);
        var grid = new DataGridView
        {
            AccessibleName = label, Dock = DockStyle.Top, Height = 150,
            BackgroundColor = Color.White, RowHeadersWidth = 24,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        grid.Columns.Add("name", "Name");
        grid.Columns.Add("value", "Value");
        XElement? collection = Find(parent, key);
        if (collection is not null)
        {
            foreach (XElement item in collection.Elements("elementProp"))
            {
                int index = grid.Rows.Add(Find(item, nameKey)?.Value ?? "", Find(item, valueKey)?.Value ?? "");
                grid.Rows[index].Tag = item;
            }
        }
        grid.CellEndEdit += (_, e) =>
        {
            DataGridViewRow row = grid.Rows[e.RowIndex];
            string name = row.Cells[0].Value?.ToString() ?? "";
            string value = row.Cells[1].Value?.ToString() ?? "";
            if (row.Tag is null && name.Length == 0 && value.Length == 0)
            {
                return;
            }
            Changing?.Invoke(new object());
            if (row.Tag is not XElement item)
            {
                if (collection is null)
                {
                    collection = JmxPlan.Property("collectionProp", key, null);
                    parent.Add(collection);
                }
                item = new XElement("elementProp", new XAttribute("name", name), new XAttribute("elementType", entryType));
                if (entryType is "Argument" or "HTTPArgument")
                {
                    item.Add(JmxPlan.Property("stringProp", "Argument.metadata", "="));
                }
                if (entryType == "HTTPArgument")
                {
                    item.Add(JmxPlan.Property("boolProp", "HTTPArgument.always_encode", true),
                        JmxPlan.Property("boolProp", "HTTPArgument.use_equals", true));
                }
                collection.Add(item);
                row.Tag = item;
            }
            item.SetAttributeValue("name", name);
            Write(item, nameKey, "stringProp", name);
            Write(item, valueKey, "stringProp", value);
            Changed?.Invoke();
        };
        grid.UserDeletedRow += (_, e) =>
        {
            if (e.Row?.Tag is XElement item)
            {
                Changing?.Invoke(new object());
                item.Remove();
                Changed?.Invoke();
            }
        };
        AddFullWidth(grid);
    }

    private static (string Label, string Key, string Tag, string Default)[] Options(string type)
    {
        return type switch
        {
            "TestPlan" =>
            [
                ("Run thread groups consecutively", "TestPlan.serialize_threadgroups", "boolProp", "false"),
                ("Run tearDown groups on shutdown", "TestPlan.tearDown_on_shutdown", "boolProp", "true")
            ],
            "ThreadGroup" =>
            [
                ("Number of threads", "ThreadGroup.num_threads", "stringProp", "1"),
                ("Ramp-up (seconds)", "ThreadGroup.ramp_time", "stringProp", "1"),
                ("On sample error", "ThreadGroup.on_sample_error", "stringProp", "continue"),
                ("Specify thread lifetime", "ThreadGroup.scheduler", "boolProp", "false"),
                ("Duration (seconds)", "ThreadGroup.duration", "stringProp", ""),
                ("Startup delay (seconds)", "ThreadGroup.delay", "stringProp", ""),
                ("Same user on each iteration", "ThreadGroup.same_user_on_next_iteration", "boolProp", "true")
            ],
            "HttpDefaultsGui" =>
            [
                ("Protocol", "HTTPSampler.protocol", "stringProp", ""),
                ("Server name or IP", "HTTPSampler.domain", "stringProp", ""),
                ("Port", "HTTPSampler.port", "stringProp", ""),
                ("Path", "HTTPSampler.path", "stringProp", ""),
                ("Content encoding", "HTTPSampler.contentEncoding", "stringProp", ""),
                ("Connect timeout (ms)", "HTTPSampler.connect_timeout", "stringProp", ""),
                ("Response timeout (ms)", "HTTPSampler.response_timeout", "stringProp", "")
            ],
            "HTTPSamplerProxy" =>
            [
                ("Protocol", "HTTPSampler.protocol", "stringProp", "http"),
                ("Server name or IP", "HTTPSampler.domain", "stringProp", ""),
                ("Port", "HTTPSampler.port", "stringProp", ""),
                ("Method", "HTTPSampler.method", "stringProp", "GET"),
                ("Path", "HTTPSampler.path", "stringProp", "/"),
                ("Content encoding", "HTTPSampler.contentEncoding", "stringProp", ""),
                ("Follow redirects", "HTTPSampler.follow_redirects", "boolProp", "false"),
                ("Use KeepAlive", "HTTPSampler.use_keepalive", "boolProp", "false"),
                ("Connect timeout (ms)", "HTTPSampler.connect_timeout", "stringProp", ""),
                ("Response timeout (ms)", "HTTPSampler.response_timeout", "stringProp", "")
            ],
            "LoopController" => [("Loop count", "LoopController.loops", "stringProp", "1")],
            "ConstantTimer" => [("Thread delay (ms)", "ConstantTimer.delay", "stringProp", "0")],
            "CSVDataSet" =>
            [
                ("Filename", "filename", "stringProp", ""),
                ("File encoding", "fileEncoding", "stringProp", ""),
                ("Variable names", "variableNames", "stringProp", ""),
                ("Delimiter", "delimiter", "stringProp", ","),
                ("Ignore first line", "ignoreFirstLine", "boolProp", "false"),
                ("Allow quoted data", "quotedData", "boolProp", "false"),
                ("Recycle on EOF", "recycle", "boolProp", "true"),
                ("Stop thread on EOF", "stopThread", "boolProp", "false")
            ],
            _ => []
        };
    }

    private static XElement? Find(XElement parent, string key)
    {
        return parent.Elements().FirstOrDefault(prop => (string?)prop.Attribute("name") == key);
    }

    private static void Write(XElement parent, string key, string tag, string value)
    {
        if (Find(parent, key) is XElement property)
        {
            property.Value = value;
        }
        else
        {
            parent.Add(JmxPlan.Property(tag, key, value));
        }
    }

    private void Value(XElement parent, string label, string key, string tag = "stringProp", string initial = "", bool multiline = false)
    {
        var prop = Find(parent, key);
        TextField(label, prop?.Value ?? initial, value =>
        {
            Write(parent, key, tag, value);
            Changed?.Invoke();
        }, multiline);
    }

    private void TextField(string label, string value, Action<string> changed, bool multiline = false)
    {
        AddField(label, CreateTextField(label, value, changed, multiline));
    }

    private TextBox CreateTextField(string label, string value, Action<string> changed, bool multiline)
    {
        var input = new TextBox
        {
            AccessibleName = label, Text = value, Dock = DockStyle.Top, Multiline = multiline,
            Height = multiline ? 46 : 24, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
            Margin = new Padding(0, 2, 0, 3)
        };
        input.TextChanged += (_, _) =>
        {
            Changing?.Invoke(input);
            changed(input.Text);
        };
        return input;
    }

    private void Flag(string label, bool value, Action<bool> changed)
    {
        var input = new CheckBox { AccessibleName = label, Checked = value, AutoSize = true, Margin = new Padding(0, 4, 0, 4) };
        input.CheckedChanged += (_, _) =>
        {
            Changing?.Invoke(new object());
            changed(input.Checked);
            Changed?.Invoke();
        };
        AddField(label, input);
    }

    private void AddField(string label, Control input)
    {
        if (input is TabControl)
        {
            AddFullWidth(input);
            return;
        }
        int row = activeFields.RowCount++;
        activeFields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        activeFields.Controls.Add(new Label
        {
            Text = label, AutoSize = true, MaximumSize = new Size(152, 0),
            Margin = new Padding(0, 5, 6, 3), ForeColor = SystemColors.ControlText
        }, 0, row);
        activeFields.Controls.Add(input, 1, row);
    }

    private void AddFullWidth(Control control)
    {
        int row = activeFields.RowCount++;
        activeFields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        activeFields.Controls.Add(control, 0, row);
        activeFields.SetColumnSpan(control, 2);
    }

    private void Section(string label)
    {
        if (label == lastSection)
        {
            return;
        }
        lastSection = label;
        var heading = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 7, 0, 2)
        };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.Controls.Add(new Label
        {
            Text = label, AutoSize = true, Margin = new Padding(0, 0, 6, 0), ForeColor = SystemColors.ControlText
        }, 0, 0);
        heading.Controls.Add(new Panel
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right, Height = 1, BackColor = SystemColors.ControlDark,
            Margin = Padding.Empty
        }, 1, 0);
        AddFullWidth(heading);
    }

    private void EditXml()
    {
        if (current is not JmxPlan.Node node)
        {
            return;
        }
        using var dialog = new Form
        {
            Text = $"Edit JMX - {node.Name}", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(780, 560), MinimumSize = new Size(500, 340), Font = Font
        };
        var text = new TextBox
        {
            AccessibleName = "Node XML", Dock = DockStyle.Fill, Multiline = true,
            AcceptsReturn = true, AcceptsTab = true, WordWrap = false, ScrollBars = ScrollBars.Both,
            Font = new Font("Consolas", 10), Text = node.Element.ToString().ReplaceLineEndings("\r\n")
        };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var apply = new Button { Text = "Apply", AutoSize = true };
        apply.Click += (_, _) =>
        {
            try
            {
                node.Replace(text.Text, () => Changing?.Invoke(new object()));
                dialog.DialogResult = DialogResult.OK;
            }
            catch (Exception ex) when (ex is XmlException or InvalidDataException)
            {
                MessageBox.Show(dialog, ex.Message, "Invalid node XML", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        actions.Controls.AddRange([apply, cancel]);
        dialog.Controls.Add(text);
        dialog.Controls.Add(actions);
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            Changed?.Invoke();
            ShowNode(node);
        }
    }
}
