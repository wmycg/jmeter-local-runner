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

using System.Xml;
using System.Xml.Linq;

namespace JMeter.LocalRunner;

internal sealed class JmxPlan
{
    internal static readonly (string Group, string Label, string Type, string Gui)[] Elements =
    [
        ("Threads", "Thread Group", "ThreadGroup", "ThreadGroupGui"),
        ("Samplers", "HTTP Request", "HTTPSamplerProxy", "HttpTestSampleGui"),
        ("Samplers", "Debug Sampler", "DebugSampler", "TestBeanGUI"),
        ("Logic Controllers", "Simple Controller", "GenericController", "LogicControllerGui"),
        ("Logic Controllers", "Loop Controller", "LoopController", "LoopControlPanel"),
        ("Config Elements", "HTTP Header Manager", "HeaderManager", "HeaderPanel"),
        ("Config Elements", "CSV Data Set Config", "CSVDataSet", "TestBeanGUI"),
        ("Config Elements", "User Defined Variables", "Arguments", "ArgumentsPanel"),
        ("Timers", "Constant Timer", "ConstantTimer", "ConstantTimerGui"),
        ("Assertions", "Response Assertion", "ResponseAssertion", "AssertionGui"),
        ("Logic Controllers", "Module Controller", "ModuleController", "ModuleControllerGui"),
        ("Logic Controllers", "Recording Controller", "RecordingController", "RecordController"),
        ("Test Plan", "HTTP(S) Test Script Recorder", "ProxyControl", "ProxyControlGui"),
        ("Listeners", "View Results Tree", "ResultCollector", "ViewResultsFullVisualizer"),
        ("Listeners", "View Results in Table", "ResultCollector", "TableVisualizer"),
        ("Listeners", "Summary Report", "ResultCollector", "SummaryReport"),
        ("Listeners", "Aggregate Report", "ResultCollector", "StatVisualizer"),
        ("Listeners", "Aggregate Graph", "ResultCollector", "StatGraphVisualizer"),
        ("Listeners", "Graph Results", "ResultCollector", "GraphVisualizer"),
        ("Listeners", "Response Time Graph", "ResultCollector", "RespTimeGraphVisualizer"),
        ("Listeners", "Simple Data Writer", "ResultCollector", "SimpleDataWriter"),
    ];

    private readonly XDocument document;

    private JmxPlan(XDocument document)
    {
        this.document = document;
        XElement root = document.Root?.Name == "jmeterTestPlan" && document.Root.Elements().Count() == 1
            ? document.Root.Element("hashTree") ?? throw new InvalidDataException("The test plan tree is missing.")
            : throw new InvalidDataException("Expected a JMeter test plan.");
        Root = ReadTree(root).SingleOrDefault()
            ?? throw new InvalidDataException("Expected one top-level test plan.");
        if (Root.Element.Name != "TestPlan")
        {
            throw new InvalidDataException("The top-level element must be a Test Plan.");
        }
    }

    internal Node Root { get; }

    internal JmxPlan Copy() => new(new XDocument(document));

    internal bool Matches(JmxPlan other) => XNode.DeepEquals(document, other.document);

    internal void Merge(JmxPlan other)
    {
        foreach (Node child in other.Root.Children)
        {
            Root.Tree.Add(new XElement(child.Element), new XElement(child.Tree));
        }
    }

    internal static JmxPlan Create()
    {
        return new JmxPlan(new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XElement("jmeterTestPlan", new XAttribute("version", "1.2"), new XAttribute("properties", "5.0"),
                new XElement("hashTree", MakeElement("Test Plan", "TestPlan", "TestPlanGui"), new XElement("hashTree")))));
    }

    internal static JmxPlan Open(string path)
    {
        return new JmxPlan(XDocument.Load(path, LoadOptions.PreserveWhitespace));
    }

    internal static IReadOnlyList<Node> OpenFragment(string path)
    {
        XElement? root = XDocument.Load(path, LoadOptions.PreserveWhitespace).Root;
        if (root?.Name != "jmeterTestPlan" || root.Elements().Count() != 1
            || root.Element("hashTree") is not XElement tree)
        {
            throw new InvalidDataException("Expected a JMeter plan fragment.");
        }
        return ReadFragment(tree);
    }

    private static Node[] ReadFragment(XElement tree)
    {
        Node[] nodes = ReadTree(tree).ToArray();
        foreach (Node node in nodes)
        {
            ValidateChildren(node);
        }
        return nodes;
    }

    internal static Node ReadBranch(XElement tree)
    {
        if (tree.Name != "hashTree" || ReadFragment(tree).SingleOrDefault() is not Node node)
        {
            throw new InvalidDataException("Expected one JMeter branch.");
        }
        return node;
    }

    private static void ValidateChildren(Node node)
    {
        _ = node.Enabled;
        foreach (Node child in node.Children)
        {
            ValidateChildren(child);
        }
    }

    internal static void SaveFragment(Node node, string path, bool asTestFragment = false)
    {
        XElement tree = node.CopyBranch();
        if (asTestFragment)
        {
            tree = new XElement("hashTree", MakeElement("Test Fragment", "TestFragmentController",
                "TestFragmentControllerGui"), tree);
        }
        SaveDocument(new XDocument(new XElement("jmeterTestPlan", new XAttribute("version", "1.2"),
            new XAttribute("properties", "5.0"), tree)), path);
    }

    internal void Save(string path) => SaveDocument(document, path);

    private static void SaveDocument(XDocument value, string path)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, "." + Guid.NewGuid().ToString("N") + ".jmx");
        try
        {
            value.Save(temporary);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static IEnumerable<Node> ReadTree(XElement tree)
    {
        using var elements = tree.Elements().GetEnumerator();
        while (elements.MoveNext())
        {
            XElement element = elements.Current;
            if (element.Name == "hashTree" || !elements.MoveNext() || elements.Current.Name != "hashTree")
            {
                throw new InvalidDataException("A JMX node is missing its matching child tree.");
            }
            yield return new Node(element, elements.Current);
        }
    }

    private static XElement MakeElement(string label, string type, string gui)
    {
        var element = new XElement(type, new XAttribute("guiclass", gui),
            new XAttribute("testclass", type), new XAttribute("testname", label), new XAttribute("enabled", "true"));
        switch (type)
        {
            case "ThreadGroup":
                element.Add(new XElement("elementProp",
                    new XAttribute("name", "ThreadGroup.main_controller"), new XAttribute("elementType", "LoopController"),
                    Property("stringProp", "LoopController.loops", "1"),
                    Property("boolProp", "LoopController.continue_forever", false)));
                element.Add(Property("stringProp", "ThreadGroup.num_threads", "1"),
                    Property("stringProp", "ThreadGroup.ramp_time", "1"),
                    Property("stringProp", "ThreadGroup.on_sample_error", "continue"),
                    Property("boolProp", "ThreadGroup.same_user_on_next_iteration", "true"));
                break;
            case "HTTPSamplerProxy":
                element.Add(new XElement("elementProp", new XAttribute("name", "HTTPsampler.Arguments"),
                    new XAttribute("elementType", "Arguments"), Property("collectionProp", "Arguments.arguments", null)));
                element.Add(Property("stringProp", "HTTPSampler.method", "GET"),
                    Property("boolProp", "HTTPSampler.follow_redirects", "true"),
                    Property("boolProp", "HTTPSampler.use_keepalive", "true"));
                break;
            case "LoopController":
                element.Add(Property("stringProp", "LoopController.loops", "1"));
                break;
            case "ConstantTimer":
                element.Add(Property("stringProp", "ConstantTimer.delay", "0"));
                break;
            case "HeaderManager":
                element.Add(Property("collectionProp", "HeaderManager.headers", null));
                break;
            case "Arguments":
                element.Add(Property("collectionProp", "Arguments.arguments", null));
                break;
            case "CSVDataSet":
                element.Add(Property("stringProp", "delimiter", ","),
                    Property("boolProp", "recycle", "true"),
                    Property("stringProp", "shareMode", "shareMode.all"));
                break;
            case "ResponseAssertion":
                element.Add(Property("collectionProp", "Asserion.test_strings", null),
                    Property("stringProp", "Assertion.test_field", "Assertion.response_data"),
                    Property("intProp", "Assertion.test_type", "16"));
                break;
            case "ProxyControl":
                element.Add(Property("stringProp", "ProxyControlGui.port", "8888"),
                    Property("boolProp", "ProxyControlGui.capture_http_headers", true),
                    Property("boolProp", "ProxyControlGui.sampler_follow_redirects", true),
                    Property("boolProp", "ProxyControlGui.use_keepalive", true),
                    Property("collectionProp", "ProxyControlGui.include_list", null),
                    Property("collectionProp", "ProxyControlGui.exclude_list", null));
                break;
        }
        BuiltInEditors.Initialize(element);
        return element;
    }

    internal static XElement Property(string tag, string name, object? value)
    {
        return new XElement(tag, new XAttribute("name", name), value);
    }

    internal sealed class Node(XElement element, XElement tree)
    {
        internal XElement Element { get; private set; } = element;
        internal XElement Tree { get; } = tree;
        internal string Name => (string?)Element.Attribute("testname") ?? Element.Name.LocalName;
        internal string Type => Element.Name.LocalName;
        internal bool Enabled => (bool?)Element.Attribute("enabled") ?? true;
        internal IEnumerable<Node> Children => ReadTree(Tree);

        internal string? ReadProperty(string key) =>
            Element.Elements().FirstOrDefault(property => (string?)property.Attribute("name") == key)?.Value;

        internal Node Add(string label, string type, string gui)
        {
            var child = new Node(MakeElement(label, type, gui), new XElement("hashTree"));
            Tree.Add(child.Element, child.Tree);
            return child;
        }

        internal Node Append(Node fragment)
        {
            var child = new Node(new XElement(fragment.Element), new XElement(fragment.Tree));
            Tree.Add(child.Element, child.Tree);
            return child;
        }

        internal XElement CopyBranch() => new("hashTree", new XElement(Element), new XElement(Tree));

        internal void Remove()
        {
            Element.Remove();
            Tree.Remove();
        }

        internal void MoveBefore(Node sibling)
        {
            Remove();
            sibling.Element.AddBeforeSelf(Element, Tree);
        }

        internal void Replace(string xml, Action changing)
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            XElement replacement = XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root!;
            if (replacement.Name != Element.Name)
            {
                throw new InvalidDataException("Keep the same JMeter element type when editing its XML.");
            }
            if ((string?)replacement.Attribute("enabled") is string enabled && enabled is not ("true" or "false" or "1" or "0"))
            {
                throw new InvalidDataException("The enabled attribute must be true or false.");
            }
            changing();
            Element.ReplaceWith(replacement);
            Element = replacement;
        }
    }
}
