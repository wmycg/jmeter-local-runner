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

namespace JMeter.LocalRunner;

internal sealed class LiveResults : UserControl
{
    private const int HistoryLimit = 300;
    private readonly Queue<Point> history = new(HistoryLimit);
    private readonly Label status = new() { Dock = DockStyle.Top, Height = 31, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label rate = Reading();
    private readonly Label average = Reading();
    private readonly Label errors = Reading();
    private readonly Label samples = Reading();
    private readonly ResultChart rateChart = new() { Dock = DockStyle.Fill };
    private readonly ResultChart averageChart = new() { Dock = DockStyle.Fill };
    private readonly ResultChart errorChart = new() { Dock = DockStyle.Fill };
    private readonly ResultChart sampleChart = new() { Dock = DockStyle.Fill };
    private long total;
    private bool collecting;

    internal LiveResults()
    {
        Dock = DockStyle.Fill;
        Padding = new Padding(12, 0, 12, 12);
        var charts = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        for (int index = 0; index < 2; index++)
        {
            charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            charts.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        }
        AddMetric(charts, 0, 0, rate, rateChart);
        AddMetric(charts, 1, 0, average, averageChart);
        AddMetric(charts, 0, 1, errors, errorChart);
        AddMetric(charts, 1, 1, samples, sampleChart);
        Controls.Add(charts);
        Controls.Add(status);
        VisibleChanged += (_, _) =>
        {
            if (Visible)
            {
                DrawCharts();
            }
        };
        status.Text = "No run yet";
    }

    internal void BeginRun(bool enabled)
    {
        collecting = enabled;
        history.Clear();
        total = 0;
        status.Text = enabled ? "Waiting for the first snapshot..." : "Live metrics off for this run";
        if (Visible)
        {
            DrawCharts();
        }
    }

    internal void Add(LiveSampleInterval interval)
    {
        if (!collecting || (history.Count > 0 && interval.Elapsed <= history.Last().Interval.Elapsed))
        {
            return;
        }
        if (history.Count == HistoryLimit)
        {
            history.Dequeue();
        }
        total += interval.Samples;
        history.Enqueue(new Point(interval, total));
        status.Text = "Live";
        if (Visible)
        {
            DrawCharts();
        }
    }

    internal void EndRun()
    {
        if (collecting)
        {
            status.Text = history.Count == 0 ? "No live metrics received" : "Run ended";
            collecting = false;
        }
    }

    private void DrawCharts()
    {
        LiveSampleInterval? latest = history.Count == 0 ? null : history.Last().Interval;
        rate.Text = latest is { } point ? $"{point.Rate:N1} samples/s" : "— samples/s";
        average.Text = latest?.Average is double mean ? $"{mean:N1} ms average" : "— ms average";
        errors.Text = latest?.ErrorRate is double errorRate ? $"{errorRate:N2}% errors" : "— % errors";
        samples.Text = latest.HasValue ? $"{total:N0} samples total" : "— samples total";
        SetTimeline(rateChart, "Throughput (samples/s)", point => point.Interval.Rate);
        SetTimeline(averageChart, "Average response (ms)", point => point.Interval.Average);
        SetTimeline(errorChart, "Error rate (%)", point => point.Interval.ErrorRate);
        SetTimeline(sampleChart, "Total samples", point => point.Total);
    }

    private void SetTimeline(ResultChart chart, string title, Func<Point, double?> value)
    {
        chart.SetTimeline(history.Select(point => (point.Interval.Elapsed, value(point))).ToArray(),
            title, "Elapsed time", origin: 0);
    }

    private static Label Reading() => new()
    {
        Dock = DockStyle.Top, Height = 30, TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(11, 0, 0, 0), BackColor = Color.FromArgb(233, 239, 245)
    };

    private static void AddMetric(TableLayoutPanel charts, int column, int row, Label reading, ResultChart chart)
    {
        var panel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(4) };
        panel.Controls.Add(chart);
        panel.Controls.Add(reading);
        charts.Controls.Add(panel, column, row);
    }

    private readonly record struct Point(LiveSampleInterval Interval, long Total);
}
