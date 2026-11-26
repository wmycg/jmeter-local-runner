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
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace JMeter.LocalRunner;

internal sealed class FunctionHelperWindow : Form
{
    private readonly ComboBox functions = new()
    {
        Width = 260, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Function"
    };
    private readonly DataGridView arguments = new()
    {
        Dock = DockStyle.Fill, AccessibleName = "Function arguments", RowHeadersVisible = false, MultiSelect = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, EditMode = DataGridViewEditMode.EditOnEnter,
    };
    private readonly TextBox expression = Output("Function expression");
    private readonly TextBox result = Output("Function result");
    private readonly TextBox variables = Output("Function variables");
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly Button add = Command("Add argument");
    private readonly Button remove = Command("Remove argument");
    private readonly Button edit = Command("Edit value...");
    private readonly Button copy = Command("Copy");
    private readonly Button evaluate = Command("Preview");
    private readonly Button reset = Command("Reset variables");
    private readonly Button help = Command("Function help");
    private readonly CancellationTokenSource lifetime = new();
    private readonly string launcher;
    private FunctionHelperSession? session;
    private string functionCall = "";
    private bool busy;
    private bool filling;

    private FunctionHelperWindow(string launcher)
    {
        this.launcher = launcher;
        Text = "Function Helper";
        ClientSize = new Size(820, 552);
        MinimumSize = new Size(580, 415);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;

        arguments.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Argument", ReadOnly = true, FillWeight = 55 });
        arguments.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Value", FillWeight = 45 });
        foreach (DataGridViewColumn column in arguments.Columns)
        {
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        }

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.Controls.Add(Bar(new Label { Text = "Function", AutoSize = true, Margin = new Padding(0, 8, 6, 0) },
            functions, help), 0, 0);
        layout.Controls.Add(arguments, 0, 1);
        layout.Controls.Add(Bar(add, remove, edit), 0, 2);
        layout.Controls.Add(new Label { Text = "Expression", AutoSize = true, Margin = new Padding(3, 7, 0, 0) }, 0, 3);
        var output = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
        output.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        output.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        output.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        output.Controls.Add(expression, 0, 0);
        output.Controls.Add(copy, 1, 0);
        output.Controls.Add(evaluate, 2, 0);
        layout.Controls.Add(output, 0, 4);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var resultTab = new TabPage("Result");
        resultTab.Controls.Add(result);
        var variablesTab = new TabPage("Variables");
        variablesTab.Controls.Add(variables);
        variablesTab.Controls.Add(Bar(reset));
        tabs.TabPages.AddRange([resultTab, variablesTab]);
        layout.Controls.Add(tabs, 0, 5);
        layout.Controls.Add(status, 0, 6);
        Controls.Add(layout);

        functions.SelectedIndexChanged += (_, _) => ShowArguments();
        arguments.CellEndEdit += (_, _) => UpdateExpression();
        arguments.SelectionChanged += (_, _) => RefreshActions();
        add.Click += (_, _) =>
        {
            int row = arguments.Rows.Add($"Argument {arguments.Rows.Count + 1}", "");
            arguments.CurrentCell = arguments.Rows[row].Cells[1];
            arguments.Focus();
            UpdateExpression();
        };
        remove.Click += (_, _) =>
        {
            if (arguments.CurrentRow is DataGridViewRow row)
            {
                arguments.Rows.Remove(row);
                UpdateExpression();
            }
        };
        edit.Click += (_, _) => EditValue();
        copy.Click += (_, _) =>
        {
            UpdateExpression();
            try
            {
                Clipboard.SetText(functionCall);
                status.Text = "Expression copied";
            }
            catch (ExternalException error)
            {
                status.Text = error.Message;
            }
        };
        evaluate.Click += async (_, _) => await RequestAsync("evaluate");
        reset.Click += async (_, _) => await RequestAsync("reset");
        help.Click += (_, _) => OpenHelp();
        Shown += async (_, _) => await LoadFunctionsAsync();
        FormClosing += (_, _) => lifetime.Cancel();
        RefreshActions();
    }

    internal static void Open(Form owner, string launcher)
    {
        using var window = new FunctionHelperWindow(launcher) { Font = owner.Font };
        window.ShowDialog(owner);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            session?.Dispose();
            lifetime.Dispose();
        }
        base.Dispose(disposing);
    }

    private async Task LoadFunctionsAsync()
    {
        busy = true;
        status.Text = "Loading functions...";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            session = new FunctionHelperSession(launcher);
            FunctionHelperSession.Entry[] catalog = await session.StartAsync(timeout.Token);
            if (IsDisposed)
            {
                return;
            }
            functions.Items.AddRange(catalog);
            status.Text = catalog.Length == 0 ? "No functions found" : "";
            if (catalog.Length != 0)
            {
                functions.SelectedIndex = 0;
            }
        }
        catch (Exception error) when (IsSessionError(error))
        {
            ShowSessionError(error);
        }
        finally
        {
            busy = false;
            RefreshActions();
        }
    }

    private async Task RequestAsync(string command)
    {
        if (session is null)
        {
            return;
        }
        arguments.EndEdit();
        UpdateExpression();
        busy = true;
        status.Text = command == "evaluate" ? "Running preview..." : "Resetting variables...";
        RefreshActions();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            FunctionHelperSession.Preview preview = await session.RequestAsync(command, functionCall, timeout.Token);
            if (IsDisposed)
            {
                return;
            }
            if (command == "evaluate")
            {
                result.Text = preview.Error ?? preview.Result;
            }
            variables.Lines = preview.Variables.Select(entry => $"{entry.Key}={entry.Value}").ToArray();
            status.Text = preview.Error is null ? "" : "Preview failed";
        }
        catch (Exception error) when (IsSessionError(error))
        {
            ShowSessionError(error);
        }
        finally
        {
            busy = false;
            RefreshActions();
        }
    }

    private static bool IsSessionError(Exception error) =>
        error is IOException or Win32Exception or JsonException or OperationCanceledException or InvalidOperationException;

    private void ShowSessionError(Exception error)
    {
        if (IsDisposed || lifetime.IsCancellationRequested)
        {
            return;
        }
        session?.Dispose();
        session = null;
        status.Text = error is OperationCanceledException ? "The Function Helper session timed out." : error.Message;
    }

    private void ShowArguments()
    {
        if (functions.SelectedItem is not FunctionHelperSession.Entry function)
        {
            return;
        }
        filling = true;
        arguments.Rows.Clear();
        for (int index = 0; index < function.Arguments.Length; index++)
        {
            string label = string.IsNullOrWhiteSpace(function.Arguments[index]) ? $"Argument {index + 1}" : function.Arguments[index];
            arguments.Rows.Add(label, "");
        }
        filling = false;
        result.Clear();
        UpdateExpression();
    }

    private void UpdateExpression()
    {
        if (!filling && functions.SelectedItem is FunctionHelperSession.Entry function)
        {
            string[] values = arguments.Rows.Cast<DataGridViewRow>()
                .Select(row => EscapeArgument(Convert.ToString(row.Cells[1].Value) ?? "")).ToArray();
            functionCall = values.Length == 0 ? "${" + function.Name + "}" : "${" + function.Name + "(" + string.Join(',', values) + ")}";
            expression.Text = functionCall;
        }
        RefreshActions();
    }

    private void EditValue()
    {
        if (arguments.CurrentRow is not DataGridViewRow row)
        {
            return;
        }
        arguments.EndEdit();
        using var dialog = new Form
        {
            Text = Convert.ToString(row.Cells[0].Value),
            Font = Font, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(630, 300),
            MinimumSize = new Size(390, 240), AutoScaleMode = AutoScaleMode.Dpi
        };
        var value = new TextBox
        {
            AccessibleName = "Argument value", Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true,
            AcceptsTab = true, ScrollBars = ScrollBars.Both, WordWrap = false, Text = Convert.ToString(row.Cells[1].Value)
        };
        var apply = Command("Apply");
        var cancel = Command("Cancel");
        apply.DialogResult = DialogResult.OK;
        cancel.DialogResult = DialogResult.Cancel;
        var actions = Bar(apply, cancel);
        actions.Dock = DockStyle.Bottom;
        dialog.Controls.Add(value);
        dialog.Controls.Add(actions);
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            row.Cells[1].Value = value.Text;
            UpdateExpression();
        }
    }

    private static string EscapeArgument(string value)
    {
        var escaped = new StringBuilder(value.Length);
        int nesting = 0;
        char previous = ' ';
        foreach (char character in value)
        {
            if (previous == '\\')
            {
                previous = ' ';
            }
            else if (previous == '$' && character == '{')
            {
                nesting++;
                previous = ' ';
            }
            else if (character == '}' && nesting > 0)
            {
                nesting--;
                previous = ' ';
            }
            else
            {
                if (character == ',' && nesting == 0)
                {
                    escaped.Append('\\');
                }
                previous = character;
            }
            escaped.Append(character);
        }
        return escaped.ToString();
    }

    private void RefreshActions()
    {
        if (IsDisposed)
        {
            return;
        }
        bool selected = functions.SelectedIndex >= 0;
        functions.Enabled = functions.Items.Count != 0 && !busy;
        arguments.Enabled = add.Enabled = copy.Enabled = help.Enabled = selected && !busy;
        remove.Enabled = edit.Enabled = selected && !busy && arguments.CurrentRow is not null;
        evaluate.Enabled = reset.Enabled = selected && session is not null && !busy;
    }

    private void OpenHelp()
    {
        if (functions.SelectedItem is not FunctionHelperSession.Entry function)
        {
            return;
        }
        string distribution = Directory.GetParent(Path.GetDirectoryName(launcher)!)!.FullName;
        string localHelp = Path.Combine(distribution, "docs", "usermanual", "functions.html");
        var uri = new UriBuilder(File.Exists(localHelp) ? new Uri(localHelp) : new Uri("https://jmeter.apache.org/usermanual/functions.html"))
        {
            Fragment = function.Name
        };
        try
        {
            Process.Start(new ProcessStartInfo(uri.Uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception error)
        {
            status.Text = error.Message;
        }
    }

    private static TextBox Output(string name) => new()
    {
        AccessibleName = name, Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
        WordWrap = false, ScrollBars = ScrollBars.Both
    };

    private static Button Command(string text) => new() { AutoSize = true, Text = text };

    private static FlowLayoutPanel Bar(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        panel.Controls.AddRange(controls);
        return panel;
    }
}
