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

internal sealed partial class BuiltInEditors
{
    private sealed record Column(string Label, string Key, string Initial = "", bool Flag = false);

    private static DataGridView CreateGrid(string label) => new()
    {
        AccessibleName = label, Dock = DockStyle.Fill, Height = 155,
        BackgroundColor = Color.White, RowHeadersWidth = 24,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };

    private void RemoveRows(DataGridView grid)
    {
        grid.UserDeletedRow += (_, e) =>
        {
            if (e.Row?.Tag is XElement { Parent: not null } item)
            {
                Edit(new object(), item.Remove);
            }
        };
    }

    private DataGridView CollectionGrid(string label, Func<XElement?> find, Func<XElement> get,
        string entryType, Column[] columns, string? nameKey = null, string? titleKey = null, Action<XElement>? initialize = null)
    {
        var grid = CreateGrid(label);
        foreach (Column column in columns)
        {
            DataGridViewColumn input = column.Flag ? new DataGridViewCheckBoxColumn() : new DataGridViewTextBoxColumn();
            input.HeaderText = column.Label;
            input.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns.Add(input);
        }
        void Populate()
        {
            grid.Rows.Clear();
            foreach (XElement entry in find()?.Elements("elementProp") ?? [])
            {
                object[] cells = columns.Select(column =>
                {
                    string value = column.Key == "" ? (string?)entry.Attribute("testname") ?? (string?)entry.Attribute("name") ?? ""
                        : Read(entry, column.Key) ?? column.Initial;
                    return column.Flag ? (object)(bool.TryParse(value, out bool flag) && flag) : value;
                }).ToArray();
                grid.Rows[grid.Rows.Add(cells)].Tag = entry;
            }
        }
        Populate();
        grid.DefaultValuesNeeded += (_, e) =>
        {
            for (int i = 0; i < columns.Length; i++)
            {
                e.Row.Cells[i].Value = columns[i].Flag ? (object)(columns[i].Initial == "true") : columns[i].Initial;
            }
        };
        grid.CellEndEdit += (_, e) =>
        {
            DataGridViewRow row = grid.Rows[e.RowIndex];
            Column column = columns[e.ColumnIndex];
            string value = column.Flag
                ? row.Cells[e.ColumnIndex].Value is true ? "true" : "false"
                : row.Cells[e.ColumnIndex].Value?.ToString() ?? "";
            if (row.Tag is XElement existing)
            {
                string? old = column.Key == "" ? (string?)existing.Attribute("testname") ?? (string?)existing.Attribute("name")
                    : Read(existing, column.Key);
                if ((old ?? column.Initial) == value)
                {
                    return;
                }
                Edit(new object(), () => UpdateEntry(existing, column, value));
            }
            else if (!row.IsNewRow && (value != column.Initial || value.Length != 0 && !column.Flag))
            {
                Edit(new object(), () =>
                {
                    var entry = JmxPlan.Property("elementProp", "", null);
                    entry.SetAttributeValue("elementType", entryType);
                    initialize?.Invoke(entry);
                    foreach (Column initial in columns.Where(item => item.Initial.Length != 0))
                    {
                        UpdateEntry(entry, initial, initial.Initial);
                    }
                    UpdateEntry(entry, column, value);
                    get().Add(entry);
                    row.Tag = entry;
                });
            }
        };
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell)
            {
                grid.EndEdit();
            }
        };
        RemoveRows(grid);
        return grid;

        void UpdateEntry(XElement entry, Column column, string value)
        {
            if (column.Key == nameKey)
            {
                entry.SetAttributeValue("name", value);
            }
            if (column.Key == titleKey)
            {
                entry.SetAttributeValue("testname", value);
            }
            if (column.Key.Length != 0)
            {
                Write(entry, column.Key, column.Flag ? "boolProp" : "stringProp", value);
            }
        }
    }

    private void AddCookies(XElement element)
    {
        const string key = "CookieManager.cookies";
        section("User-defined cookies");
        addField("Cookies", CollectionGrid("Cookies", () => Find(element, key), () => GetCollection(element, key),
            "Cookie",
            [
                new("Name", ""), new("Value", "Cookie.value"), new("Domain", "Cookie.domain"),
                new("Path", "Cookie.path", "/"), new("Secure", "Cookie.secure", "false", Flag: true)
            ],
            nameKey: "", titleKey: "",
            initialize: entry =>
            {
                Write(entry, "Cookie.expires", "longProp", "0");
                Write(entry, "Cookie.path_specified", "boolProp", "true");
                Write(entry, "Cookie.domain_specified", "boolProp", "true");
            }));
    }

    private void AddRequestBody(XElement element, bool defaults)
    {
        const string bodyKey = "HTTPSampler.postBodyRaw";
        const string argsKey = "HTTPsampler.Arguments";
        const string valuesKey = "Arguments.arguments";
        const string filesKey = "HTTPsampler.Files";
        const string fileValuesKey = "HTTPFileArgs.files";
        shown.Add(bodyKey);
        section("Request data");
        var tabs = new TabControl { AccessibleName = "Request data", Dock = DockStyle.Top, Height = 195 };
        var parameters = new TabPage("Parameters");
        var raw = new TabPage("Body Data");
        tabs.TabPages.AddRange([parameters, raw]);
        XElement? FindArguments() => Find(element, argsKey) is XElement args ? Find(args, valuesKey) : null;
        XElement GetArguments() => GetCollection(GetElement(element, argsKey, "Arguments"), valuesKey);
        XElement[] ReadArguments() => (FindArguments()?.Elements("elementProp") ?? []).ToArray();
        var parameterGrid = CollectionGrid("Parameters", FindArguments, GetArguments, "HTTPArgument",
            [
                new("Name", "Argument.name"), new("Value", "Argument.value"),
                new("URL Encode", "HTTPArgument.always_encode", "true", Flag: true),
                new("Include Equals", "HTTPArgument.use_equals", "true", Flag: true),
                new("Content Type", "HTTPArgument.content_type")
            ],
            nameKey: "Argument.name", initialize: entry =>
            {
                Write(entry, "Argument.metadata", "stringProp", "=");
            });
        parameters.Controls.Add(parameterGrid);
        bool rawMode = string.Equals(Read(element, bodyKey), "true", StringComparison.OrdinalIgnoreCase);
        var body = new TextBox
        {
            AccessibleName = "Body data", Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true,
            AcceptsTab = true, ScrollBars = ScrollBars.Both, WordWrap = false,
            Font = new Font("Consolas", 10),
            Text = rawMode ? BodyContents().ReplaceLineEndings("\r\n") : ""
        };
        raw.Controls.Add(body);
        if (!defaults)
        {
            var files = new TabPage("Files Upload");
            files.Controls.Add(CollectionGrid("Files upload",
                () => Find(element, filesKey) is XElement parent ? Find(parent, fileValuesKey) : null,
                () => GetCollection(GetElement(element, filesKey, "HTTPFileArgs"), fileValuesKey), "HTTPFileArg",
                [new("File path", "File.path"), new("Parameter name", "File.paramname"), new("MIME type", "File.mimetype")],
                nameKey: "File.path"));
            tabs.TabPages.Add(files);
        }
        tabs.SelectedTab = rawMode ? raw : parameters;
        if (rawMode)
        {
            parameterGrid.Rows.Clear();
        }
        bool selecting = false;
        tabs.Selecting += (_, e) =>
        {
            if (selecting || e.TabPage == null || (e.TabPage != raw && e.TabPage != parameters))
            {
                return;
            }
            var newRawMode = e.TabPage == raw;
            if (newRawMode == rawMode)
            {
                return;
            }
            parameterGrid.EndEdit();
            if (newRawMode && ReadArguments().Any(entry => !string.IsNullOrEmpty(Read(entry, "Argument.name"))) ||
                !newRawMode && BodyContents().Length != 0)
            {
                e.Cancel = true;
                MessageBox.Show(tabs, newRawMode ? "Remove named parameters before switching to Body Data."
                    : "Clear Body Data before switching to Parameters.", "Request data", MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            selecting = true;
            try
            {
                body.Text = newRawMode ? BodyContents().ReplaceLineEndings("\r\n") : "";
                Edit(new object(), () =>
                {
                    if (newRawMode)
                    {
                        Write(element, bodyKey, "boolProp", "true");
                        if (body.Text.Length != 0)
                        {
                            SetBody(body.Text);
                        }
                    }
                    else
                    {
                        if (defaults && Find(element, bodyKey) is XElement marker)
                        {
                            marker.Remove();
                        }
                        else
                        {
                            Write(element, bodyKey, "boolProp", "false");
                        }
                        FindArguments()?.RemoveNodes();
                    }
                    parameterGrid.Rows.Clear();
                    rawMode = newRawMode;
                });
            }
            finally
            {
                selecting = false;
            }
        };
        body.TextChanged += (_, _) =>
        {
            if (!selecting && rawMode)
            {
                Edit(body, () => SetBody(body.Text));
            }
        };
        addField("Request data", tabs);

        string BodyContents() => string.Concat(ReadArguments().Select(entry => Read(entry, "Argument.value")));

        void SetBody(string value)
        {
            XElement collection = GetArguments();
            XElement[] arguments = ReadArguments();
            XElement? entry = arguments.Length == 1 ? arguments[0] : null;
            if (entry is null)
            {
                collection.RemoveNodes();
                entry = JmxPlan.Property("elementProp", "", null);
                entry.SetAttributeValue("elementType", "HTTPArgument");
                collection.Add(entry);
            }
            Write(entry, "HTTPArgument.always_encode", "boolProp", "false");
            Write(entry, "Argument.metadata", "stringProp", "=");
            Write(entry, "Argument.value", "stringProp", value.ReplaceLineEndings("\r\n"));
        }
    }
}
