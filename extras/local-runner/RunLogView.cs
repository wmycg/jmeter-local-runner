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

using System.Text;

namespace JMeter.LocalRunner;

internal sealed class RunLogView : UserControl
{
    private const int TailBytes = 128 * 1024;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
    private readonly Font logFont = new("Consolas", 10);
    private readonly TextBox output = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, WordWrap = false, ScrollBars = ScrollBars.Both,
        BackColor = SystemColors.Window, AccessibleName = "JMeter log output"
    };
    private readonly CheckBox pause = new() { Text = "Pause updates", AutoSize = true, Enabled = false };
    private readonly Label status = new() { Text = "No run log yet", AutoSize = true, Margin = new Padding(10, 6, 3, 3) };
    private string? path;
    private bool follow;
    private bool active;
    private bool reading;
    private int revision;
    private long? observedLength;

    internal RunLogView()
    {
        Dock = DockStyle.Fill;
        output.Font = logFont;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
        bar.Controls.AddRange([pause, status]);
        Controls.Add(output);
        Controls.Add(bar);
        timer.Tick += async (_, _) => await RefreshLogAsync();
        pause.CheckedChanged += (_, _) => UpdateRefresh();
    }

    internal void SetRun(string? logPath, bool running)
    {
        bool newPath = path != logPath;
        if (!newPath && follow == running)
        {
            return;
        }

        path = logPath;
        follow = running;
        revision++;
        observedLength = null;
        pause.Enabled = running && path is not null;
        if (newPath)
        {
            output.Clear();
            status.Text = path is null ? "No run log yet" : "Waiting for JMeter log...";
        }
        if (newPath || !running)
        {
            pause.Checked = false;
        }
        UpdateRefresh();
    }

    internal void SetActive(bool visible)
    {
        if (visible != active)
        {
            active = visible;
            UpdateRefresh();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            active = false;
            timer.Dispose();
            logFont.Dispose();
        }
        base.Dispose(disposing);
    }

    private bool CanRead => active && !pause.Checked && path is not null;

    private void UpdateRefresh()
    {
        timer.Enabled = CanRead && follow;
        if (CanRead)
        {
            _ = RefreshLogAsync();
        }
    }

    private async Task RefreshLogAsync()
    {
        if (!CanRead || reading || path is not string file)
        {
            return;
        }
        reading = true;
        int currentRevision = revision;
        long? knownLength = observedLength;
        try
        {
            Tail? tail = await Task.Run(() => ReadTailAsync(file, knownLength));
            if (CanRead && currentRevision == revision && tail is { } update)
            {
                observedLength = update.Length;
                if (output.Text != update.Text)
                {
                    output.Text = update.Text;
                    output.SelectionStart = output.TextLength;
                    output.ScrollToCaret();
                }
                status.Text = update.Length > TailBytes ? "Showing the latest 128 KiB" : "";
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (CanRead && currentRevision == revision)
            {
                observedLength = null;
                status.Text = error is FileNotFoundException or DirectoryNotFoundException
                    ? follow ? "Waiting for JMeter log..." : "No JMeter log was written"
                    : error.Message;
            }
        }
        finally
        {
            reading = false;
            if (currentRevision != revision && CanRead)
            {
                _ = RefreshLogAsync();
            }
        }
    }

    private static async Task<Tail?> ReadTailAsync(string file, long? knownLength)
    {
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, FileOptions.Asynchronous);
        long length = stream.Length;
        if (length == knownLength)
        {
            return null;
        }
        var buffer = new byte[(int)Math.Min(length, TailBytes)];
        stream.Seek(length - buffer.Length, SeekOrigin.Begin);
        int count = await stream.ReadAtLeastAsync(buffer, buffer.Length, false)
            .ConfigureAwait(false);
        int start = 0;
        if (length > TailBytes)
        {
            while (start < count && (buffer[start] & 0xc0) == 0x80)
            {
                start++;
            }
        }
        else if (buffer.AsSpan(0, count).StartsWith(Encoding.UTF8.Preamble))
        {
            start = Encoding.UTF8.Preamble.Length;
        }
        return new Tail(length - buffer.Length + count, Encoding.UTF8.GetString(buffer, start, count - start));
    }

    private readonly record struct Tail(long Length, string Text);
}
