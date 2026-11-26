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

using System.Xml.Linq;

namespace JMeter.LocalRunner;

internal sealed partial class NodeEditor
{
    private static readonly (string Label, string Key, bool Default)[] ResultSaveFields =
    [
        ("Save as XML", "xml", false),
        ("CSV column names", "fieldNames", true),
        ("Timestamp", "timestamp", true),
        ("Elapsed time", "time", true),
        ("Sample label", "label", true),
        ("Response code", "code", true),
        ("Response message", "message", true),
        ("Thread name", "threadName", true),
        ("Data type", "dataType", true),
        ("Success", "success", true),
        ("Assertion failure message", "saveAssertionResultsFailureMessage", true),
        ("Received bytes", "bytes", true),
        ("Sent bytes", "sentBytes", true),
        ("Thread counts", "threadCounts", true),
        ("URL", "url", true),
        ("Response filename", "fileName", false),
        ("Latency", "latency", true),
        ("Connection time", "connectTime", true),
        ("Encoding", "encoding", false),
        ("Sample and error count", "sampleCount", false),
        ("Hostname", "hostname", false),
        ("Idle time", "idleTime", true),
        ("Request headers (XML)", "requestHeaders", false),
        ("Sampler data (XML)", "samplerData", false),
        ("Response headers (XML)", "responseHeaders", false),
        ("Response body (XML)", "responseData", false),
        ("Response body on error (XML)", "responseDataOnError", false),
        ("Sub-results (XML)", "subresults", true),
        ("Assertions (XML)", "assertions", true),
    ];

    private void ConfigureResultSaveOptions(XElement collector)
    {
        XElement? property = collector.Elements("objProp").FirstOrDefault(element => (string?)element.Element("name") == "saveConfig");
        XElement? value = property?.Element("value");
        if (value?.Attribute("reference") is not null)
        {
            MessageBox.Show(this, "This listener shares its save configuration with another JMX element.",
                "Result save options", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dialog = new Form
        {
            Text = "Result save options", ClientSize = new Size(700, 460), StartPosition = FormStartPosition.CenterParent,
            MinimumSize = new Size(470, 380), Font = Font
        };
        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 3, Padding = new Padding(12) };
        for (int column = 0; column < fields.ColumnCount; column++)
        {
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / fields.ColumnCount));
        }
        var options = ResultSaveFields.Select(field => new CheckBox
        {
            Text = field.Label, AutoSize = true, MaximumSize = new Size(175, 0),
            Checked = value is null ? field.Default : (string?)value.Element(field.Key) is "true" or "1"
        }).ToArray();
        fields.Controls.AddRange(options);
        int row = (options.Length + fields.ColumnCount - 1) / fields.ColumnCount;
        var assertionMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Assertion results to save", Width = 165 };
        assertionMode.Items.AddRange(["None", "First", "All"]);
        assertionMode.SelectedIndex = int.TryParse((string?)value?.Element("assertionsResultsToSave"), out int mode)
            ? Math.Clamp(mode, 0, 2) : 0;
        fields.Controls.Add(new Label { Text = "Assertion results to save", AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        fields.Controls.Add(assertionMode, 1, row);
        var apply = new Button { Text = "Apply", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6)
        };
        actions.Controls.AddRange([cancel, apply]);
        dialog.Controls.Add(fields);
        dialog.Controls.Add(actions);
        dialog.AcceptButton = apply;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var saved = value is null ? new XElement("value", new XAttribute("class", "SampleSaveConfiguration")) : new XElement(value);
        for (int index = 0; index < ResultSaveFields.Length; index++)
        {
            saved.SetElementValue(ResultSaveFields[index].Key, options[index].Checked);
        }
        saved.SetElementValue("assertionsResultsToSave", assertionMode.SelectedIndex);
        if (XNode.DeepEquals(value, saved))
        {
            return;
        }
        Changing?.Invoke(new object());
        if (property is null)
        {
            collector.Add(new XElement("objProp", new XElement("name", "saveConfig"), saved));
        }
        else if (value is null)
        {
            property.Add(saved);
        }
        else
        {
            value.ReplaceWith(saved);
        }
        Changed?.Invoke();
    }
}
