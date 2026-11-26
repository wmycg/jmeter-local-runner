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

using System.Drawing.Drawing2D;
using System.Globalization;

namespace JMeter.LocalRunner;

internal sealed class ResultChart : Control
{
    private static readonly Color Accent = Color.FromArgb(27, 94, 155);
    private static readonly Color Grid = Color.FromArgb(221, 227, 233);
    private static readonly Color TextColor = Color.FromArgb(35, 45, 59);
    private (string Label, double Value)[] bars = [];
    private (long Time, double? Value)[] intervals = [];
    private string metric = "";
    private string timeAxis = "";
    private long? timeOrigin;

    internal ResultChart()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
    }

    internal void SetBars((string Label, double Value)[] values, string title)
    {
        bars = values;
        metric = title;
        AccessibleName = $"Aggregate graph, {title}";
        Dock = DockStyle.Top;
        Height = Math.Max(175, 78 + bars.Length * 28);
        Invalidate();
    }

    internal void SetTimeline(SortedDictionary<long, JtlResults.Interval> timeline)
    {
        SetTimeline(timeline.Select(pair => (pair.Key, (double?)pair.Value.Average)).ToArray(),
            "Average (ms)", "Time since first interval");
    }

    internal void SetTimeline((long Time, double? Value)[] values, string title, string axisLabel, long? origin = null)
    {
        intervals = values;
        metric = title;
        timeAxis = axisLabel;
        timeOrigin = origin;
        AccessibleName = $"{title} over time";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var text = new SolidBrush(TextColor);
        if (bars.Length > 0)
        {
            PaintBars(e, text);
        }
        else if (intervals.Length > 0)
        {
            PaintTimeline(e.Graphics, text);
        }
        else
        {
            e.Graphics.DrawString(metric.Length == 0 ? "No data to plot" : $"{metric}   |   No data",
                Font, text, 14, 11);
        }
    }

    private void PaintBars(PaintEventArgs e, Brush text)
    {
        Graphics graphics = e.Graphics;
        int labelWidth = Math.Min(270, Width / 3);
        int right = Width - 85;
        int plotWidth = right - labelWidth;
        if (plotWidth <= 0)
        {
            return;
        }
        double maximum = Math.Max(1, bars.Max(bar => bar.Value));
        graphics.DrawString(metric, Font, text, labelWidth, 14);
        using var lines = new Pen(Grid);
        using var fill = new SolidBrush(Accent);
        using var labelFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        for (int tick = 0; tick <= 4; tick++)
        {
            float x = labelWidth + plotWidth * tick / 4f;
            graphics.DrawLine(lines, x, 46, x, Height - 15);
            graphics.DrawString(Number(maximum * tick / 4), Font, text, x + 2, 28);
        }

        int first = Math.Max(0, (e.ClipRectangle.Top - 46) / 28);
        int last = Math.Min(bars.Length, (e.ClipRectangle.Bottom - 46) / 28 + 1);
        for (int index = first; index < last; index++)
        {
            (string label, double value) = bars[index];
            int y = 46 + index * 28;
            graphics.DrawString(label, Font, text, new RectangleF(12, y + 3, labelWidth - 20, 22), labelFormat);
            float barWidth = (float)(value * plotWidth / maximum);
            graphics.FillRectangle(fill, labelWidth, y + 2, Math.Max(1, barWidth), 17);
            graphics.DrawString(Number(value), Font, text, labelWidth + barWidth + 5, y + 1);
        }
    }

    private void PaintTimeline(Graphics graphics, Brush text)
    {
        const int left = 79;
        const int top = 46;
        int bottom = Height - 62;
        int right = Width - 42;
        if (bottom <= top || right <= left)
        {
            return;
        }
        double maximum = Math.Max(1, intervals.Max(point => point.Value ?? 0));
        long start = intervals.Length == 1 && timeOrigin.HasValue ? timeOrigin.Value : intervals[0].Time;
        long offset = start - (timeOrigin ?? start);
        long duration = Math.Max(1, intervals[^1].Time - start);
        graphics.DrawString(metric, Font, text, 14, 11);
        graphics.DrawString(timeAxis, Font, text, left, bottom + 29);
        using var lines = new Pen(Grid);
        using var series = new Pen(Accent, 2);
        using var dot = new SolidBrush(Accent);
        for (int tick = 0; tick <= 4; tick++)
        {
            float y = bottom - (bottom - top) * tick / 4f;
            graphics.DrawLine(lines, left, y, right, y);
            graphics.DrawString(Number(maximum * tick / 4), Font, text, 8, y - 7);
            float x = left + (right - left) * tick / 4f;
            graphics.DrawLine(lines, x, top, x, bottom);
            graphics.DrawString($"{Number(offset / 1000d + duration * tick / 4000d)} s", Font, text, x - 10,
                bottom + 6);
        }
        PointF? previous = null;
        foreach ((long time, double? value) in intervals)
        {
            if (value is not double number)
            {
                previous = null;
                continue;
            }
            var point = new PointF(left + (float)((right - left) * (double)(time - start) / duration),
                bottom - (float)((bottom - top) * number / maximum));
            if (previous is PointF prior)
            {
                graphics.DrawLine(series, prior, point);
            }
            if (intervals.Length <= right - left)
            {
                graphics.FillEllipse(dot, point.X - 2, point.Y - 2, 4, 4);
            }
            previous = point;
        }
    }

    private static string Number(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);
}
