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
using System.Xml.Linq;

namespace JMeter.LocalRunner;

internal sealed partial class BuiltInEditors(
    ISet<string> shown, Action<string> section, Action<string, Control> addField,
    Action<object> changing, Action changed)
{
    internal static readonly (string Group, string Label, string Type, string Gui)[] Elements =
    [
        ("Threads", "setUp Thread Group", "SetupThreadGroup", "SetupThreadGroupGui"),
        ("Threads", "tearDown Thread Group", "PostThreadGroup", "PostThreadGroupGui"),
        ("Threads", "Open Model Thread Group", "OpenModelThreadGroup", "OpenModelThreadGroupGui"),
        ("Threads", "Test Fragment", "TestFragmentController", "TestFragmentControllerGui"),
        ("Samplers", "JSR223 Sampler", "JSR223Sampler", "TestBeanGUI"),
        ("Samplers", "JDBC Request", "JDBCSampler", "TestBeanGUI"),
        ("Samplers", "TCP Sampler", "TCPSampler", "TCPSamplerGui"),
        ("Samplers", "FTP Request", "FTPSampler", "FtpTestSamplerGui"),
        ("Samplers", "JMS Point-to-Point", "JMSSampler", "JMSSamplerGui"),
        ("Samplers", "JMS Publisher", "PublisherSampler", "JMSPublisherGui"),
        ("Samplers", "JMS Subscriber", "SubscriberSampler", "JMSSubscriberGui"),
        ("Samplers", "Java Request", "JavaSampler", "JavaTestSamplerGui"),
        ("Samplers", "JUnit Request", "JUnitSampler", "JUnitTestSamplerGui"),
        ("Logic Controllers", "If Controller", "IfController", "IfControllerPanel"),
        ("Logic Controllers", "While Controller", "WhileController", "WhileControllerGui"),
        ("Logic Controllers", "ForEach Controller", "ForeachController", "ForeachControlPanel"),
        ("Logic Controllers", "Transaction Controller", "TransactionController", "TransactionControllerGui"),
        ("Logic Controllers", "Include Controller", "IncludeController", "IncludeControllerGui"),
        ("Logic Controllers", "Runtime Controller", "RunTime", "RunTimeGui"),
        ("Config Elements", "HTTP Request Defaults", "ConfigTestElement", "HttpDefaultsGui"),
        ("Config Elements", "TCP Sampler Config", "ConfigTestElement", "TCPConfigGui"),
        ("Config Elements", "FTP Request Defaults", "ConfigTestElement", "FtpConfigGui"),
        ("Config Elements", "HTTP Cookie Manager", "CookieManager", "CookiePanel"),
        ("Config Elements", "HTTP Cache Manager", "CacheManager", "CacheManagerGui"),
        ("Config Elements", "JDBC Connection Configuration", "JDBCDataSource", "TestBeanGUI"),
        ("Config Elements", "Random Variable", "RandomVariableConfig", "TestBeanGUI"),
        ("Timers", "Uniform Random Timer", "UniformRandomTimer", "UniformRandomTimerGui"),
        ("Timers", "Gaussian Random Timer", "GaussianRandomTimer", "GaussianRandomTimerGui"),
        ("Timers", "Poisson Random Timer", "PoissonRandomTimer", "PoissonRandomTimerGui"),
        ("Timers", "Synchronizing Timer", "SyncTimer", "TestBeanGUI"),
        ("Timers", "Constant Throughput Timer", "ConstantThroughputTimer", "TestBeanGUI"),
        ("Timers", "JSR223 Timer", "JSR223Timer", "TestBeanGUI"),
        ("Assertions", "Duration Assertion", "DurationAssertion", "DurationAssertionGui"),
        ("Assertions", "Size Assertion", "SizeAssertion", "SizeAssertionGui"),
        ("Assertions", "JSON Assertion", "JSONPathAssertion", "JSONPathAssertionGui"),
        ("Assertions", "JSR223 Assertion", "JSR223Assertion", "TestBeanGUI"),
        ("Pre Processors", "JSR223 PreProcessor", "JSR223PreProcessor", "TestBeanGUI"),
        ("Pre Processors", "JDBC PreProcessor", "JDBCPreProcessor", "TestBeanGUI"),
        ("Post Processors", "Regular Expression Extractor", "RegexExtractor", "RegexExtractorGui"),
        ("Post Processors", "JSON Extractor", "JSONPostProcessor", "JSONPostProcessorGui"),
        ("Post Processors", "XPath2 Extractor", "XPath2Extractor", "XPath2ExtractorGui"),
        ("Post Processors", "Debug PostProcessor", "DebugPostProcessor", "TestBeanGUI"),
        ("Post Processors", "JSR223 PostProcessor", "JSR223PostProcessor", "TestBeanGUI"),
        ("Post Processors", "JDBC PostProcessor", "JDBCPostProcessor", "TestBeanGUI"),
        ("Listeners", "JSR223 Listener", "JSR223Listener", "TestBeanGUI"),
        ("Listeners", "Backend Listener", "BackendListener", "BackendListenerGui")
    ];

    private static readonly (string, string)[] ScopeChoices =
    [
        ("Main sample only", "parent"), ("Sub-samples only", "children"),
        ("Main sample and sub-samples", "all"), ("JMeter variable", "variable")
    ];

    private static readonly (string, string)[] ErrorActions =
    [
        ("Continue", "continue"), ("Start next thread loop", "startnextloop"),
        ("Stop thread", "stopthread"), ("Stop test", "stoptest"), ("Stop test now", "stoptestnow")
    ];

    internal static void AddFields(JmxPlan.Node node, ISet<string> shown, Action<string> section,
        Action<string, Control> addField, Action<object> changing, Action changed)
    {
        new BuiltInEditors(shown, section, addField, changing, changed).Show(node.Element);
    }

    internal static void AddPluginFields(JmxPlan.Node node, PluginEditorCatalog.Component component, ISet<string> shown,
        Action<string> section, Action<string, Control> addField, Action<object> changing, Action changed)
    {
        var editor = new BuiltInEditors(shown, section, addField, changing, changed);
        section("Plugin configuration");
        foreach (PluginEditorCatalog.Field field in component.Fields)
        {
            editor.Add(node.Element, new Field(field.Label, field.Key, field.DefaultValue ?? "",
                field.Kind == "boolean" ? "boolProp" : "stringProp",
                field.Choices?.Select(choice => (choice.Label, choice.Value)).ToArray(),
                Multiline: field.Kind == "multiline", File: field.Kind == "file", Password: field.Kind == "password"));
        }
    }

    internal static void Initialize(XElement element)
    {
        string type = Type(element);
        if (Fields(type) is Field[] fields)
        {
            foreach (Field field in fields.Where(field => field.NewValue is not null))
            {
                Write(element, field.Key, field.Tag, field.NewValue!);
            }
        }
        switch (type)
        {
            case "TestPlan":
                GetCollection(GetElement(element, "TestPlan.user_defined_variables", "Arguments"), "Arguments.arguments");
                break;
            case "SetupThreadGroup":
            case "PostThreadGroup":
                XElement loop = GetElement(element, "ThreadGroup.main_controller", "LoopController");
                Write(loop, "LoopController.loops", "stringProp", "1");
                Write(loop, "LoopController.continue_forever", "boolProp", "false");
                Write(element, "ThreadGroup.num_threads", "stringProp", "1");
                Write(element, "ThreadGroup.ramp_time", "stringProp", "1");
                Write(element, "ThreadGroup.on_sample_error", "stringProp", "continue");
                Write(element, "ThreadGroup.same_user_on_next_iteration", "boolProp", "true");
                break;
            case "HttpDefaultsGui":
                GetCollection(GetElement(element, "HTTPsampler.Arguments", "Arguments"), "Arguments.arguments");
                break;
            case "CookieManager":
                GetCollection(element, "CookieManager.cookies");
                break;
            case "ResponseAssertion":
                Write(element, "Assertion.test_type", "intProp", "2");
                break;
            case "JavaSampler":
                InitializeJavaParameters(element);
                break;
            case "BackendListener":
                GetArguments(element, "arguments");
                break;
            case "JMSSampler":
                GetArguments(element, "JMSSampler.jndiProperties");
                GetJmsProperties(element, "arguments");
                break;
            case "PublisherSampler":
                GetJmsProperties(element, "jms.jmsProperties");
                break;
        }
    }

    private void Show(XElement element)
    {
        string type = Type(element);
        if (Fields(type) is Field[] fields)
        {
            section("Configuration");
            foreach (Field field in fields)
            {
                Add(element, field);
            }
        }
        switch (type)
        {
            case "ThreadGroup":
            case "SetupThreadGroup":
            case "PostThreadGroup":
                AddThreadLoop(element);
                break;
            case "ResponseAssertion":
                AddResponseAssertion(element);
                break;
            case "SizeAssertion":
            case "DurationAssertion":
                AddScope(element, assertion: true, variableScope: type == "SizeAssertion");
                break;
            case "RegexExtractor":
            case "JSONPostProcessor":
            case "XPath2Extractor":
                AddScope(element);
                break;
            case "CookieManager":
                AddCookies(element);
                break;
            case "HTTPSamplerProxy":
            case "HttpDefaultsGui":
                AddRequestBody(element, type == "HttpDefaultsGui");
                break;
            case "TCPSampler":
            case "TCPConfigGui":
                AddTcpInheritableFlag(element, "TCP_NODELAY", "TCPSampler.nodelay");
                AddTcpInheritableFlag(element, "Close connection", "TCPSampler.closeConnection");
                break;
            case "JavaSampler":
            case "BackendListener":
                AddArguments(element, "arguments", "Parameters");
                break;
            case "JMSSampler":
                AddJmsCommunicationStyle(element);
                AddArguments(element, "JMSSampler.jndiProperties", "JNDI properties");
                AddJmsProperties(element, "arguments");
                break;
            case "PublisherSampler":
                AddJmsProperties(element, "jms.jmsProperties");
                break;
        }
    }

    private static string Type(XElement element)
    {
        string? gui = ((string?)element.Attribute("guiclass"))?.Split('.').Last();
        return gui is "HttpDefaultsGui" or "TCPConfigGui" or "FtpConfigGui"
            ? gui
            : element.Name.LocalName.Split('.').Last();
    }

    private static XElement? Find(XElement parent, string key)
    {
        return parent.Elements().FirstOrDefault(property =>
            ((string?)property.Attribute("name") ?? (string?)property.Element("name")) == key);
    }

    private static string? Read(XElement parent, string key)
    {
        XElement? property = Find(parent, key);
        return property?.HasElements == true ? (string?)property.Element("value") : property?.Value;
    }

    private static void Write(XElement parent, string key, string tag, string value)
    {
        XElement? property = Find(parent, key);
        if (property is null)
        {
            parent.Add(JmxPlan.Property(tag, key, value));
            return;
        }
        if (property.HasElements)
        {
            // Older DoubleProperty entries store their fields in nested XML.
            property.ReplaceWith(JmxPlan.Property(tag, key, value));
            return;
        }
        property.Name = tag;
        property.Value = value;
    }

    private static XElement GetElement(XElement parent, string key, string type)
    {
        if (Find(parent, key) is XElement existing)
        {
            return existing;
        }
        var element = JmxPlan.Property("elementProp", key, null);
        element.SetAttributeValue("elementType", type);
        parent.Add(element);
        return element;
    }

    private static XElement GetCollection(XElement parent, string key)
    {
        if (Find(parent, key) is XElement existing)
        {
            return existing;
        }
        XElement collection = JmxPlan.Property("collectionProp", key, null);
        parent.Add(collection);
        return collection;
    }

    private void Edit(object source, Action edit)
    {
        changing(source);
        edit();
        changed();
    }

    private sealed record Field(string Label, string Key, string Default = "", string Tag = "stringProp",
        (string Label, string Value)[]? Choices = null, bool Multiline = false, bool File = false,
        bool Password = false, string? NewValue = null);

    private sealed record ChoiceItem(string Label, string Value)
    {
        public override string ToString() => Label;
    }

    private static Field Flag(string label, string key, bool initial = false, bool? newValue = null)
        => new(label, key, initial ? "true" : "false", "boolProp",
            NewValue: newValue is null ? null : newValue.Value ? "true" : "false");

    private static Field Choice(string label, string key, string initial, params (string, string)[] values)
        => new(label, key, initial, Choices: values);

    private static Field Choice(string label, string key, string initial, params string[] values)
        => Choice(label, key, initial, values.Select(value => (value, value)).ToArray());

    private void Add(XElement parent, Field field, bool rootProperty = true)
    {
        if (rootProperty && !shown.Add(field.Key))
        {
            return;
        }
        string value = Read(parent, field.Key) ?? field.Default;
        if (field.Key == "calcMode" && int.TryParse(value, out int legacyMode) && legacyMode is >= 0 and <= 4)
        {
            value = $"calcMode.{legacyMode + 1}";
        }
        if (field.Choices is not null)
        {
            AddChoice(field.Label, value, field.Choices, selected => Write(parent, field.Key, field.Tag, selected));
        }
        else if (field.Tag == "boolProp" && bool.TryParse(value, out bool enabled))
        {
            AddFlag(field.Label, enabled, on => Write(parent, field.Key, field.Tag, on ? "true" : "false"));
        }
        else
        {
            AddText(field.Label, value, text => Write(parent, field.Key, "stringProp", text),
                field.Multiline, field.File, field.Password);
        }
    }

    private void AddFlag(string label, bool value, Action<bool> write)
    {
        var input = new CheckBox { AccessibleName = label, Checked = value, AutoSize = true, Margin = new Padding(0, 6, 0, 6) };
        input.CheckedChanged += (_, _) => Edit(new object(), () => write(input.Checked));
        addField(label, input);
    }

    private void AddChoice(string label, string value, (string Label, string Value)[] options, Action<string> write)
    {
        var input = new ComboBox
        {
            AccessibleName = label, Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(0, 4, 0, 6)
        };
        foreach (var (caption, stored) in options)
        {
            input.Items.Add(new ChoiceItem(caption, stored));
        }
        if (input.Items.Cast<ChoiceItem>().FirstOrDefault(item => item.Value == value) is ChoiceItem selected)
        {
            input.SelectedItem = selected;
        }
        else
        {
            input.SelectedIndex = input.Items.Add(new ChoiceItem(value, value));
        }
        input.SelectionChangeCommitted += (_, _) =>
        {
            if (input.SelectedItem is ChoiceItem choice)
            {
                Edit(new object(), () => write(choice.Value));
            }
        };
        addField(label, input);
    }

    private void AddText(string label, string value, Action<string> write, bool multiline = false,
        bool file = false, bool password = false)
    {
        var input = new TextBox
        {
            AccessibleName = label, Text = value, Dock = DockStyle.Top, Multiline = multiline,
            Height = multiline ? 100 : 24, AcceptsReturn = multiline,
            ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
            UseSystemPasswordChar = password, Margin = new Padding(0, 4, 0, 6)
        };
        input.TextChanged += (_, _) => Edit(input, () => write(input.Text));
        if (!file)
        {
            addField(label, input);
            return;
        }
        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(input, 0, 0);
        var browse = new Button { Text = "Browse...", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { FileName = input.Text, Title = label };
            if (dialog.ShowDialog(browse) == DialogResult.OK)
            {
                input.Text = dialog.FileName;
            }
        };
        row.Controls.Add(browse, 1, 0);
        addField(label, row);
    }

    private void AddThreadLoop(XElement element)
    {
        if (element.Name.LocalName == "ThreadGroup" && Find(element, "ThreadGroup.main_controller") is not null)
        {
            return;
        }
        XElement? loop = Find(element, "ThreadGroup.main_controller");
        AddText("Loop count", (loop is null ? null : Read(loop, "LoopController.loops")) ?? "1", value =>
        {
            if (loop is null)
            {
                loop = GetElement(element, "ThreadGroup.main_controller", "LoopController");
                Write(loop, "LoopController.continue_forever", "boolProp", "false");
            }
            Write(loop, "LoopController.loops", "stringProp", value);
        });
    }

    private void AddScope(XElement element, bool assertion = false, bool variableScope = true)
    {
        section("Apply to");
        string key = assertion ? "Assertion.scope" : "Sample.scope";
        Add(element, Choice("Sample scope", key, "parent", variableScope ? ScopeChoices : ScopeChoices[..3]));
        if (variableScope)
        {
            Add(element, new("Variable name", "Scope.variable"));
        }
    }

    private void AddResponseAssertion(XElement element)
    {
        const string key = "Assertion.test_type";
        shown.Add(key);
        section("Pattern matching");
        int ReadType() => int.TryParse(Read(element, key), out int value) ? value : 2;
        void WriteType(int value) => Write(element, key, "intProp", value.ToString(CultureInfo.InvariantCulture));
        const int typeMask = 1 | 2 | 8 | 16;
        AddChoice("Matching rule", (ReadType() & typeMask).ToString(CultureInfo.InvariantCulture),
            [("Contains (regex)", "2"), ("Matches (regex)", "1"), ("Equals", "8"), ("Substring", "16")],
            value => WriteType((ReadType() & ~typeMask) | int.Parse(value, CultureInfo.InvariantCulture)));
        AddFlag("Negate matches", (ReadType() & 4) != 0, enabled => WriteType(enabled ? ReadType() | 4 : ReadType() & ~4));
        AddFlag("Match any pattern", (ReadType() & 32) != 0, enabled => WriteType(enabled ? ReadType() | 32 : ReadType() & ~32));
        var patterns = CreateGrid("Patterns to test");
        patterns.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Pattern" });
        foreach (XElement pattern in Find(element, "Asserion.test_strings")?.Elements("stringProp") ?? [])
        {
            patterns.Rows[patterns.Rows.Add(pattern.Value)].Tag = pattern;
        }
        patterns.CellEndEdit += (_, e) =>
        {
            DataGridViewRow row = patterns.Rows[e.RowIndex];
            string value = row.Cells[0].Value as string ?? "";
            if (row.Tag is XElement original)
            {
                if (original.Value != value)
                {
                    Edit(new object(), () => original.Value = value);
                }
            }
            else if (value.Length != 0)
            {
                Edit(new object(), () =>
                {
                    var pattern = JmxPlan.Property("stringProp", value.GetHashCode().ToString(CultureInfo.InvariantCulture), value);
                    GetCollection(element, "Asserion.test_strings").Add(pattern);
                    row.Tag = pattern;
                });
            }
        };
        RemoveRows(patterns);
        addField("Patterns to test", patterns);
        AddScope(element, assertion: true);
    }
}
