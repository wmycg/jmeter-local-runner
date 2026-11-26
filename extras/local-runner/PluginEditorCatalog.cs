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

using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace JMeter.LocalRunner;

internal sealed class PluginEditorCatalog
{
    private static readonly HashSet<string> Groups = new(StringComparer.Ordinal)
    {
        "Threads", "Samplers", "Logic Controllers", "Config Elements", "Timers",
        "Assertions", "Pre Processors", "Post Processors", "Listeners"
    };
    private readonly Dictionary<(string Type, string Gui), Component> entries = [];

    internal IEnumerable<Component> Components => entries.Values.OrderBy(c => c.Label, StringComparer.CurrentCultureIgnoreCase);

    internal void Load(string? launcher, Action<string> report)
    {
        entries.Clear();
        if (launcher is null || Path.GetDirectoryName(Path.GetDirectoryName(launcher)) is not string home)
        {
            return;
        }
        string directory = Path.Combine(home, "lib", "ext");
        if (!Directory.Exists(directory))
        {
            return;
        }
        try
        {
            foreach (string path in Directory.GetFiles(directory, "*.jmeter-ui.json").Order(StringComparer.Ordinal))
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    Component component = JsonSerializer.Deserialize<Component>(stream, new JsonSerializerOptions
                    {
                        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                    }) ?? throw new InvalidDataException("The component descriptor is empty.");
                    Validate(component);
                    if (!entries.TryAdd((component.Type, component.Gui), component))
                    {
                        throw new InvalidDataException("A descriptor is already registered for this component.");
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or XmlException or InvalidDataException)
                {
                    report($"{Path.GetFileName(path)}: {e.Message}");
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            report(e.Message);
        }
    }

    private static void Validate(Component component)
    {
        if (string.IsNullOrWhiteSpace(component.Type) || string.IsNullOrWhiteSpace(component.Gui)
            || string.IsNullOrWhiteSpace(component.Label) || !Groups.Contains(component.Group)
            || component.Fields is not { Length: > 0 })
        {
            throw new InvalidDataException("A component requires a type, GUI class, label, group, and fields.");
        }
        XmlConvert.VerifyNCName(component.Type);
        if (JmxPlan.Elements.Concat(BuiltInEditors.Elements).Any(e => e.Type == component.Type && e.Gui == component.Gui))
        {
            throw new InvalidDataException("The descriptor duplicates a built-in component.");
        }
        var keys = new HashSet<string>(StringComparer.Ordinal) { "TestPlan.comments" };
        foreach (Field field in component.Fields)
        {
            if (field is null || string.IsNullOrWhiteSpace(field.Label) || string.IsNullOrWhiteSpace(field.Key)
                || !keys.Add(field.Key) || field.Kind is not ("text" or "boolean" or "multiline" or "password" or "file" or "choice"))
            {
                throw new InvalidDataException("Each field needs a label, a unique property key, and a supported kind.");
            }
            if (field.Kind == "boolean" && field.Default is not (null or "true" or "false")
                || field.Kind == "choice" && (field.Choices is not { Length: > 0 }
                    || field.Choices.Any(choice => choice is null || choice.Value is null || string.IsNullOrWhiteSpace(choice.Label))
                    || field.Choices.Select(choice => choice.Value).Distinct(StringComparer.Ordinal).Count() != field.Choices.Length
                    || (field.Default is not null && !field.Choices.Any(choice => choice.Value == field.Default))))
            {
                throw new InvalidDataException($"Invalid default or choices for '{field.Label}'.");
            }
        }
    }

    internal Component? Find(JmxPlan.Node node) =>
        entries.GetValueOrDefault((node.Type, (string?)node.Element.Attribute("guiclass") ?? ""));

    internal sealed record Component(string Type, string Gui, string Label, string Group, Field[] Fields)
    {
        internal void Initialize(XElement element)
        {
            foreach (Field field in Fields)
            {
                if (field.DefaultValue is string value)
                {
                    element.Add(JmxPlan.Property(field.Kind == "boolean" ? "boolProp" : "stringProp", field.Key, value));
                }
            }
        }
    }

    internal sealed record Field(string Label, string Key, string Kind, string? Default, Choice[]? Choices)
    {
        internal string? DefaultValue => Default ?? Kind switch
        {
            "choice" => Choices![0].Value,
            "boolean" => "false",
            _ => null
        };
    }
    internal sealed record Choice(string Label, string Value);
}
