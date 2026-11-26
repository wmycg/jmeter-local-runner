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
using System.Xml;
using Microsoft.VisualBasic.FileIO;

namespace JMeter.LocalRunner;

internal sealed class ResultViewer : Form
{
    private static readonly (string Title, string Field)[] SampleColumns =
    [
        ("Timestamp", "timeStamp"), ("Thread name", "threadName"), ("Label", "label"),
        ("Sample time (ms)", "elapsed"), ("Status", "success"), ("Response code", "responseCode"),
        ("Response message", "responseMessage"), ("Bytes", "bytes"), ("Sent bytes", "sentBytes"),
        ("Latency (ms)", "Latency"), ("Connect time (ms)", "Connect"), ("URL", "URL")
    ];
    private static readonly string[] SummaryColumns =
    [
        "Label", "# Samples", "Average", "Min", "Max", "Std. Dev.", "Error %", "Throughput (req/s)",
        "Received KB/s", "Sent KB/s", "Avg. Bytes"
    ];
    private static readonly string[] AggregateColumns =
    [
        "Label", "# Samples", "Average", "Median", "90% Line", "95% Line", "99% Line", "Min", "Max", "Error %",
        "Throughput (req/s)", "Received KB/s", "Sent KB/s"
    ];

    private readonly string path;
    private readonly CancellationTokenSource cancellation = new();
    private readonly TabControl views = new() { Dock = DockStyle.Fill };
    private readonly TextBox search = new() { Width = 215, PlaceholderText = "Label, thread, or response", AccessibleName = "Search results" };
    private readonly ComboBox filter = new() { Width = 118, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Sample status" };
    private readonly CheckBox group = new() { Text = "Include thread group", AutoSize = true };
    private readonly CheckBox endStamp = new() { Text = "End timestamps", AutoSize = true };
    private readonly Button apply = new() { Text = "Apply", AutoSize = true };
    private readonly Button export = new() { Text = "Export…", AutoSize = true, Enabled = false };
    private readonly ToolStripStatusLabel status = new();
    private readonly Button previous = new() { Text = "Previous", AutoSize = true, Enabled = false };
    private readonly Button next = new() { Text = "Next", AutoSize = true, Enabled = false };
    private readonly ComboBox graphMetric = new() { Width = 140, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Graph metric" };
    private readonly NumericUpDown interval = new() { Minimum = 1, Maximum = 3600000, Value = 1000, Increment = 1000, Width = 85, AccessibleName = "Graph interval in milliseconds" };
    private readonly DataGridView samples = Grid("Sample results");
    private readonly DataGridView summary = Grid("Summary Report");
    private readonly DataGridView aggregate = Grid("Aggregate Report");
    private readonly TreeView tree = new() { Dock = DockStyle.Fill, HideSelection = false, AccessibleName = "Sample result tree" };
    private readonly TextBox samplerResult = Details("Sampler result");
    private readonly TextBox request = Details("Request");
    private readonly TextBox response = Details("Response");
    private readonly ComboBox responseFormat = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, AccessibleName = "Render response as"
    };
    private readonly Label responseStatus = new() { AutoSize = true, Margin = new Padding(8, 7, 0, 0) };
    private readonly TextBox assertions = Details("Assertion Results");
    private readonly ResultChart aggregateChart = new() { Dock = DockStyle.Fill };
    private readonly ResultChart timeChart = new() { Dock = DockStyle.Fill };
    private JtlResults? data;
    private JtlResults.Query? activeQuery;
    private JtlSample? selectedSample;
    private bool loading;

    private ResultViewer(string path, string? listenerGui, bool includeThreadGroup, string? sampleFilter)
    {
        this.path = path;
        Text = "Results - " + Path.GetFileName(path);
        ClientSize = new Size(1120, 660);
        MinimumSize = new Size(800, 465);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;

        filter.Items.AddRange(["All samples", "Successes", "Failures"]);
        filter.SelectedIndex = sampleFilter switch { "success" => 1, "failure" => 2, _ => 0 };
        group.Checked = includeThreadGroup;
        graphMetric.Items.AddRange(["Average (ms)", "Median (ms)", "90% Line (ms)", "95% Line (ms)", "99% Line (ms)", "Min (ms)", "Max (ms)"]);
        graphMetric.SelectedIndex = 0;

        foreach ((string title, string field) in SampleColumns)
        {
            AddColumn(samples, title, field is "elapsed" or "bytes" or "sentBytes" or "Latency" or "Connect");
        }
        FillColumns(summary, SummaryColumns);
        FillColumns(aggregate, AggregateColumns);

        responseFormat.Items.AddRange(Enum.GetNames<ResponseBody.Format>());
        responseFormat.SelectedIndex = (int)ResponseBody.Format.Text;
        responseFormat.SelectedIndexChanged += (_, _) => ShowResponse();
        var responseView = new Panel { Dock = DockStyle.Fill };
        responseView.Controls.Add(response);
        responseView.Controls.Add(Bar(new Label { Text = "Render as", AutoSize = true, Margin = new Padding(0, 7, 5, 0) },
            responseFormat, responseStatus));
        var detailTabs = new TabControl { Dock = DockStyle.Fill };
        detailTabs.TabPages.AddRange([
            Tab("Sampler result", samplerResult), Tab("Request", request), Tab("Response", responseView),
            Tab("Assertions", assertions)
        ]);
        var split = new SplitContainer { Dock = DockStyle.Fill, Width = ClientSize.Width, SplitterDistance = 320 };
        split.Panel1.Controls.Add(tree);
        split.Panel2.Controls.Add(detailTabs);

        var aggregateGraph = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        aggregateGraph.Controls.Add(aggregateChart);
        var aggregateView = new Panel { Dock = DockStyle.Fill };
        aggregateView.Controls.Add(aggregateGraph);
        aggregateView.Controls.Add(Bar(new Label { Text = "Metric", AutoSize = true, Margin = new Padding(0, 7, 5, 0) }, graphMetric));
        var timeView = new Panel { Dock = DockStyle.Fill };
        timeView.Controls.Add(timeChart);
        timeView.Controls.Add(Bar(new Label { Text = "Interval (ms)", AutoSize = true, Margin = new Padding(0, 7, 5, 0) }, interval));
        var labels = new[]
        {
            "View Results in Table", "View Results Tree", "Summary Report", "Aggregate Report",
            "Aggregate Graph", "Response Time Graph"
        };
        Control[] panels = [samples, split, summary, aggregate, aggregateView, timeView];
        for (int index = 0; index < labels.Length; index++)
        {
            views.TabPages.Add(Tab(labels[index], panels[index]));
        }

        var paging = Bar(previous, next);
        paging.Dock = DockStyle.Bottom;
        var footer = new StatusStrip();
        footer.Items.Add(status);
        Controls.Add(views);
        Controls.Add(paging);
        Controls.Add(Bar(search, filter, group, endStamp, apply, export));
        Controls.Add(footer);
        AcceptButton = apply;

        string? listener = listenerGui?.Split('.').Last();
        views.SelectedIndex = listener switch
        {
            "ViewResultsFullVisualizer" or "AssertionVisualizer" or "ComparisonVisualizer" => 1,
            "SummaryReport" => 2,
            "StatVisualizer" => 3,
            "StatGraphVisualizer" => 4,
            "RespTimeGraphVisualizer" or "GraphVisualizer" => 5,
            _ => 0,
        };
        tree.AfterSelect += (_, e) => ShowDetails(e.Node?.Tag as JtlSample);
        views.SelectedIndexChanged += (_, _) => RefreshActions();
        graphMetric.SelectedIndexChanged += (_, _) => ShowAggregateChart();
        interval.ValueChanged += async (_, _) => await LoadResultsAsync();
        apply.Click += async (_, _) => await LoadResultsAsync();
        previous.Click += async (_, _) => await ChangePageAsync(-JtlResults.PageSize);
        next.Click += async (_, _) => await ChangePageAsync(JtlResults.PageSize);
        export.Click += (_, _) => Export();
        Shown += async (_, _) => await LoadResultsAsync();
        FormClosing += (_, _) => cancellation.Cancel();
    }

    internal static void Show(Form owner, string path, string? listenerGui = null, bool includeThreadGroup = false,
        string? sampleFilter = null)
    {
        using var viewer = new ResultViewer(path, listenerGui, includeThreadGroup, sampleFilter) { Font = owner.Font };
        viewer.ShowDialog(owner);
        viewer.cancellation.Dispose();
    }

    private async Task LoadResultsAsync()
    {
        if (loading)
        {
            return;
        }
        var query = new JtlResults.Query(search.Text.Trim(), filter.SelectedIndex switch
        {
            1 => "success", 2 => "failure", _ => null
        }, group.Checked, !endStamp.Checked, 0, (long)interval.Value);
        await LoadAsync(async token =>
        {
            JtlResults result = await Task.Run(() => JtlResults.Load(path, query, token), token);
            if (IsDisposed || token.IsCancellationRequested)
            {
                return;
            }
            data = result;
            activeQuery = query;
            AddReportRows(summary, result, SummaryRow);
            AddReportRows(aggregate, result, AggregateRow);
            ShowSamples(result.Page);
            ShowAggregateChart();
            timeChart.SetTimeline(result.Timeline);
        });
    }

    private Task ChangePageAsync(int delta)
    {
        if (activeQuery is null || loading)
        {
            return Task.CompletedTask;
        }
        JtlResults.Query query = activeQuery with { Offset = activeQuery.Offset + delta };
        return LoadAsync(async token =>
        {
            List<JtlSample> page = await Task.Run(() => JtlResults.ReadPage(path, query, token), token);
            if (!IsDisposed && !token.IsCancellationRequested)
            {
                activeQuery = query;
                ShowSamples(page);
            }
        });
    }

    private async Task LoadAsync(Func<CancellationToken, Task> operation)
    {
        loading = true;
        RefreshActions();
        try
        {
            await operation(cancellation.Token);
            if (!IsDisposed)
            {
                status.Text = data is { MatchingRecords: > 0 } && activeQuery is not null
                    ? $"{data.Total.Count:N0} samples  |  {data.Total.Failures:N0} errors  |  "
                      + $"Records {activeQuery.Offset + 1:N0}–{Math.Min(activeQuery.Offset + JtlResults.PageSize, data.MatchingRecords):N0} of {data.MatchingRecords:N0}"
                    : "No matching samples";
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or MalformedLineException or InvalidDataException)
        {
            if (!IsDisposed)
            {
                status.Text = error.Message;
            }
        }
        finally
        {
            loading = false;
            if (!IsDisposed)
            {
                RefreshActions();
            }
        }
    }

    private void RefreshActions()
    {
        bool sampleView = views.SelectedIndex is 0 or 1;
        previous.Parent!.Visible = sampleView;
        previous.Enabled = !loading && activeQuery is { Offset: > 0 };
        next.Enabled = !loading && activeQuery is not null && data is not null
            && activeQuery.Offset + JtlResults.PageSize < data.MatchingRecords;
        apply.Enabled = interval.Enabled = !loading;
        export.Enabled = !loading && views.SelectedIndex >= 2 && data is { MatchingRecords: > 0 };
        if (loading)
        {
            status.Text = "Reading results…";
        }
    }

    private static DataGridView Grid(string accessibleName) => new()
    {
        AccessibleName = accessibleName, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ReadOnly = true,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, BackgroundColor = Color.White,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells, SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };

    private static TextBox Details(string name) => new()
    {
        AccessibleName = name, Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
        WordWrap = false, BackColor = Color.White
    };

    private static FlowLayoutPanel Bar(params Control[] controls)
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 4, 6, 4) };
        bar.Controls.AddRange(controls);
        return bar;
    }

    private static TabPage Tab(string text, Control content)
    {
        var tab = new TabPage(text);
        tab.Controls.Add(content);
        return tab;
    }

    private static void AddColumn(DataGridView grid, string header, bool numeric)
    {
        var column = new DataGridViewTextBoxColumn { HeaderText = header, SortMode = DataGridViewColumnSortMode.Automatic };
        if (numeric)
        {
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            column.ValueType = typeof(double);
        }
        grid.Columns.Add(column);
    }

    private static void FillColumns(DataGridView grid, string[] headers)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            AddColumn(grid, headers[i], i > 0);
            if (headers[i] == "Error %")
            {
                grid.Columns[i].DefaultCellStyle.Format = "P2";
            }
            else if (headers[i] is "Std. Dev." or "Avg. Bytes" or "Throughput (req/s)" or "Received KB/s" or "Sent KB/s")
            {
                grid.Columns[i].DefaultCellStyle.Format = "N2";
            }
        }
    }

    private void ShowSamples(List<JtlSample> page)
    {
        samples.Rows.Clear();
        tree.BeginUpdate();
        tree.Nodes.Clear();
        try
        {
            foreach (JtlSample sample in page)
            {
                bool failed = sample.Failures > 0;
                int index = samples.Rows.Add(SampleColumns.Select(column => SampleCell(sample, column.Field)).ToArray());
                if (failed)
                {
                    samples.Rows[index].DefaultCellStyle.ForeColor = Color.Firebrick;
                }
                tree.Nodes.Add(SampleNode(sample));
            }
        }
        finally
        {
            tree.EndUpdate();
        }
        tree.SelectedNode = tree.Nodes.Count > 0 ? tree.Nodes[0] : null;
        if (tree.SelectedNode is null)
        {
            ShowDetails(null);
        }
    }

    private static object? SampleCell(JtlSample sample, string field) => field switch
    {
        "timeStamp" => sample.Timestamp() is long stamp
            ? DateTimeOffset.FromUnixTimeMilliseconds(stamp).ToLocalTime().DateTime
            : null,
        "success" => sample.Failures > 0 ? "Failure" : "Success",
        "elapsed" or "bytes" or "sentBytes" or "Latency" or "Connect" => sample.Number(field),
        _ => sample.Read(field)
    };

    private static TreeNode SampleNode(JtlSample sample)
    {
        string label = sample.Label.Length == 0 ? "(unnamed sample)" : sample.Label;
        var node = new TreeNode(label) { Tag = sample, ForeColor = sample.Failures > 0 ? Color.Firebrick : Color.Empty };
        foreach (JtlSample child in sample.Children)
        {
            node.Nodes.Add(SampleNode(child));
        }
        return node;
    }

    private void ShowDetails(JtlSample? sample)
    {
        selectedSample = sample;
        samplerResult.Text = sample is null ? "" : Lines(sample.Fields
            .Where(pair => pair.Key is not ("requestHeader" or "responseHeader" or "responseData" or "samplerData" or "queryString" or "cookies"))
            .Select(pair => $"{pair.Key}: {pair.Value}"));
        request.Text = sample is null ? "" : Sections(
            ("URL", sample.Read("URL")), ("Method", sample.Read("method")), ("Request headers", sample.Read("requestHeader")),
            ("Cookies", sample.Read("cookies")), ("Query string", sample.Read("queryString")), ("Sampler data", sample.Read("samplerData")));
        ShowResponse();
        assertions.Text = sample is null ? "" : string.Join(Environment.NewLine + Environment.NewLine,
            sample.Assertions.Select(assertion => Lines(assertion.Elements().Select(field => $"{field.Name.LocalName}: {field.Value}"))));
    }

    private void ShowResponse()
    {
        JtlSample? sample = selectedSample;
        string body = sample?.Read("responseData") ?? "";
        responseFormat.Enabled = body.Length > 0;
        if (sample is null)
        {
            responseStatus.Text = "";
            response.Clear();
            return;
        }
        (string preview, string status) = ResponseBody.Render(body, (ResponseBody.Format)responseFormat.SelectedIndex);
        responseStatus.Text = status;
        response.Text = Sections(
            ("Response headers", sample.Read("responseHeader")), ("Response body", preview),
            ("Response file", sample.Read("responseFile")), ("Redirect location", sample.Read("redirectLocation")));
        response.Select(0, 0);
        response.ScrollToCaret();
    }

    private static string Sections(params (string Title, string Value)[] sections) =>
        string.Join(Environment.NewLine + Environment.NewLine, sections.Where(part => part.Value.Length > 0)
            .Select(part => part.Title + Environment.NewLine + part.Value));

    private static string Lines(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines);

    private static object[] SummaryRow(JtlResults.Statistics row) =>
        [row.Label, row.Count, (long)row.Average, row.Min, row.Max, row.StandardDeviation, row.ErrorRate,
            row.Throughput, row.ReceivedKb, row.SentKb, row.AverageBytes];

    private static object[] AggregateRow(JtlResults.Statistics row) =>
        [row.Label, row.Count, (long)row.Average, row.Median, row.P90, row.P95, row.P99, row.Min, row.Max,
            row.ErrorRate, row.Throughput, row.ReceivedKb, row.SentKb];

    private static void AddReportRows(DataGridView grid, JtlResults result, Func<JtlResults.Statistics, object[]> cells)
    {
        grid.Rows.Clear();
        if (result.MatchingRecords == 0)
        {
            return;
        }
        foreach (JtlResults.Statistics row in result.Rows)
        {
            grid.Rows.Add(cells(row));
        }
        int total = grid.Rows.Add(cells(result.Total));
        grid.Rows[total].DefaultCellStyle.BackColor = Color.FromArgb(234, 240, 249);
    }

    private void ShowAggregateChart()
    {
        if (data is null)
        {
            return;
        }
        aggregateChart.SetBars(data.Rows.Select(row => (row.Label, graphMetric.SelectedIndex switch
        {
            1 => row.Median, 2 => row.P90, 3 => row.P95, 4 => row.P99, 5 => row.Min, 6 => row.Max, _ => row.Average
        })).ToArray(), graphMetric.Text);
    }

    private void Export()
    {
        bool chart = views.SelectedIndex is 4 or 5;
        using var dialog = new SaveFileDialog
        {
            Filter = chart ? "PNG image (*.png)|*.png" : "CSV file (*.csv)|*.csv",
            FileName = views.SelectedTab?.Text
        };
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.FileName is not { Length: > 0 } outputPath)
        {
            return;
        }
        try
        {
            if (chart)
            {
                var control = views.SelectedIndex == 4 ? aggregateChart : timeChart;
                using var image = new Bitmap(control.Width, control.Height);
                control.DrawToBitmap(image, control.ClientRectangle);
                image.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png);
            }
            else
            {
                DataGridView grid = views.SelectedIndex == 2 ? summary : aggregate;
                using var output = new StreamWriter(outputPath, append: false, new System.Text.UTF8Encoding(true));
                output.WriteLine(string.Join(',', grid.Columns.Cast<DataGridViewColumn>().Select(column => Csv(column.HeaderText))));
                foreach (DataGridViewRow row in grid.Rows)
                {
                    output.WriteLine(string.Join(',', row.Cells.Cast<DataGridViewCell>().Select(cell =>
                        Csv(cell.OwningColumn.HeaderText == "Error %" && cell.Value is double rate
                            ? rate.ToString("P2", CultureInfo.InvariantCulture)
                            : Convert.ToString(cell.Value, CultureInfo.InvariantCulture) ?? ""))));
                }
            }
            status.Text = $"Saved {Path.GetFileName(outputPath)}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        {
            status.Text = error.Message;
        }
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
