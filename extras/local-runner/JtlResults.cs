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
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;

namespace JMeter.LocalRunner;

internal sealed record JtlSample(
    IReadOnlyDictionary<string, string> Fields, IReadOnlyList<JtlSample> Children, IReadOnlyList<XElement> Assertions)
{
    internal string Read(string field) => Fields.TryGetValue(field, out string? value) ? value : "";
    internal long? Number(string field) => long.TryParse(Read(field), NumberStyles.Integer,
        CultureInfo.InvariantCulture, out long value) ? value : null;
    internal string Label => Read("label");
    internal long Count => Math.Max(1, Number("SampleCount") ?? 1);
    internal long Failures => Math.Clamp(Number("ErrorCount") ?? (Read("success") == "false" ? Count : 0), 0, Count);
    internal long Elapsed => Math.Max(0, Number("elapsed") ?? 0);

    internal long? Timestamp()
    {
        if (Number("timeStamp") is long epoch && epoch is >= -62135596800000 and <= 253402300799999)
        {
            return epoch;
        }
        if (DateTimeOffset.TryParse(Read("timeStamp"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal, out DateTimeOffset time)
            || DateTimeOffset.TryParse(Read("timeStamp"), CultureInfo.CurrentCulture,
                DateTimeStyles.AssumeLocal, out time))
        {
            return time.ToUnixTimeMilliseconds();
        }
        return null;
    }
}

internal sealed record JtlResults(
    long MatchingRecords, List<JtlSample> Page, List<JtlResults.Statistics> Rows,
    JtlResults.Statistics Total, SortedDictionary<long, JtlResults.Interval> Timeline)
{
    internal const int PageSize = 500;

    private static readonly Dictionary<string, string> XmlFields = new(StringComparer.Ordinal)
    {
        ["ts"] = "timeStamp", ["t"] = "elapsed", ["lb"] = "label", ["rc"] = "responseCode",
        ["rs"] = "responseCode", ["rm"] = "responseMessage", ["tn"] = "threadName", ["dt"] = "dataType",
        ["s"] = "success", ["by"] = "bytes", ["sby"] = "sentBytes", ["ng"] = "grpThreads", ["na"] = "allThreads",
        ["sc"] = "SampleCount", ["ec"] = "ErrorCount", ["lt"] = "Latency", ["ct"] = "Connect",
        ["it"] = "IdleTime", ["hn"] = "Hostname", ["de"] = "Encoding",
    };

    internal sealed record Query(string Search, string? Filter, bool ByThreadGroup, bool StampIsStart,
        long Offset, long IntervalMs)
    {
        internal bool Matches(JtlSample sample)
        {
            if (Filter == "failure" && sample.Failures == 0 || Filter == "success" && sample.Failures == sample.Count)
            {
                return false;
            }
            return Search.Length == 0
                || sample.Label.Contains(Search, StringComparison.OrdinalIgnoreCase)
                || sample.Read("threadName").Contains(Search, StringComparison.OrdinalIgnoreCase)
                || sample.Read("responseCode").Contains(Search, StringComparison.OrdinalIgnoreCase)
                || sample.Read("responseMessage").Contains(Search, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static JtlResults Load(string path, Query query, CancellationToken cancellation)
    {
        var byLabel = new Dictionary<string, Statistics>(StringComparer.Ordinal);
        var total = new Statistics("TOTAL");
        var timeline = new SortedDictionary<long, Interval>();
        var page = new List<JtlSample>(PageSize);
        long matching = 0;

        foreach (JtlSample sample in Read(path))
        {
            cancellation.ThrowIfCancellationRequested();
            if (!query.Matches(sample))
            {
                continue;
            }
            if (matching >= query.Offset && page.Count < PageSize)
            {
                page.Add(sample);
            }
            matching++;

            string label = sample.Label;
            if (query.ByThreadGroup)
            {
                string thread = sample.Read("threadName");
                label = thread[..Math.Max(0, thread.LastIndexOf(' '))] + ":" + label;
            }
            if (!byLabel.TryGetValue(label, out Statistics? row))
            {
                row = new Statistics(label);
                byLabel.Add(label, row);
            }
            long? stamp = sample.Timestamp();
            long? start = query.StampIsStart ? stamp : stamp - sample.Elapsed;
            long? end = query.StampIsStart ? stamp + sample.Elapsed : stamp;
            row.Add(sample, start, end);
            total.Add(sample, start, end);

            if (start is long startMs)
            {
                long key = startMs - startMs % query.IntervalMs;
                if (!timeline.TryGetValue(key, out Interval? interval))
                {
                    interval = new Interval();
                    timeline.Add(key, interval);
                }
                interval.Add(sample);
            }
        }

        List<Statistics> rows = byLabel.Values.ToList();
        foreach (Statistics row in rows)
        {
            row.Complete();
        }
        total.Complete();
        return new JtlResults(matching, page, rows, total, timeline);
    }

    internal static List<JtlSample> ReadPage(string path, Query query, CancellationToken cancellation)
    {
        var page = new List<JtlSample>(PageSize);
        long offset = query.Offset;
        foreach (JtlSample sample in Read(path))
        {
            cancellation.ThrowIfCancellationRequested();
            if (query.Matches(sample) && offset-- <= 0)
            {
                page.Add(sample);
                if (page.Count == PageSize)
                {
                    break;
                }
            }
        }
        return page;
    }

    private static IEnumerable<JtlSample> Read(string path)
    {
        using var reader = new StreamReader(path);
        int first;
        do
        {
            first = reader.Read();
        } while (first != -1 && char.IsWhiteSpace((char)first));
        if (first == -1)
        {
            return [];
        }
        return first == '<' ? ReadXml(path) : ReadCsv(path);
    }

    private static IEnumerable<JtlSample> ReadCsv(string path)
    {
        string? firstLine;
        using (var firstReader = new StreamReader(path))
        {
            do
            {
                firstLine = firstReader.ReadLine();
            } while (firstLine is not null && string.IsNullOrWhiteSpace(firstLine));
        }

        char delimiter = ',';
        if (firstLine is not null)
        {
            char[] delimiters = [',', '\t', ';', '|'];
            delimiter = delimiters.MaxBy(candidate => firstLine.Count(c => c == candidate));
        }
        using var parser = new TextFieldParser(path)
        {
            Delimiters = [delimiter.ToString()],
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false,
        };
        string[]? columns = parser.ReadFields();
        if (columns is null)
        {
            yield break;
        }
        if (!Array.Exists(columns, static column => column is "timeStamp" or "elapsed" or "label" or "success"))
        {
            throw new InvalidDataException("The CSV JTL requires JMeter column headers.");
        }
        while (!parser.EndOfData && parser.ReadFields() is string[] values)
        {
            if (values.Length != columns.Length)
            {
                throw new InvalidDataException($"JTL row ending at line {parser.LineNumber - 1} has an unexpected field count.");
            }
            var fields = new Dictionary<string, string>(columns.Length, StringComparer.Ordinal);
            for (int i = 0; i < columns.Length; i++)
            {
                fields.TryAdd(columns[i], values[i]);
            }
            yield return new JtlSample(fields, [], []);
        }
    }

    private static IEnumerable<JtlSample> ReadXml(string path)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "testResults")
        {
            throw new InvalidDataException("Expected a JMeter XML results file.");
        }
        if (reader.IsEmptyElement)
        {
            yield break;
        }
        bool legacy = reader.GetAttribute("version") == "1.0";
        reader.ReadStartElement();
        while (reader.MoveToContent() == XmlNodeType.Element)
        {
            if (IsSample(reader.LocalName))
            {
                yield return ReadXmlSample((XElement)XNode.ReadFrom(reader), legacy, 0);
            }
            else
            {
                reader.Skip();
            }
        }
        reader.ReadEndElement();
        while (reader.Read())
        {
        }
    }

    private static bool IsSample(string name) => name is "sample" or "httpSample"
        || name.EndsWith("SampleResult", StringComparison.Ordinal);

    private static JtlSample ReadXmlSample(XElement element, bool legacy, int depth)
    {
        if (depth >= 128)
        {
            throw new InvalidDataException("JTL sub-samples are nested more than 128 levels deep.");
        }
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XAttribute field in element.Attributes())
        {
            string name = field.Name.LocalName;
            fields[XmlFields.GetValueOrDefault(name, name)] = legacy ? System.Net.WebUtility.UrlDecode(field.Value) : field.Value;
        }
        var children = new List<JtlSample>();
        var assertions = new List<XElement>();
        foreach (XElement child in element.Elements())
        {
            string name = child.Name.LocalName;
            if (IsSample(name))
            {
                children.Add(ReadXmlSample(child, legacy, depth + 1));
            }
            else if (name == "assertionResult")
            {
                assertions.Add(child);
            }
            else
            {
                fields.TryAdd(name == "java.net.URL" ? "URL" : name, child.Value);
            }
        }
        return new JtlSample(fields, children, assertions);
    }

    internal sealed class Statistics(string label)
    {
        private readonly Dictionary<long, long> distribution = [];
        private double sum;
        private double sumSquares;
        private long minStart = long.MaxValue;
        private long maxEnd = long.MinValue;
        private long bytes;
        private long sentBytes;

        internal string Label { get; } = label;
        internal long Count { get; private set; }
        internal long Failures { get; private set; }
        internal long Min { get; private set; } = long.MaxValue;
        internal long Max { get; private set; }
        internal long Median { get; private set; }
        internal long P90 { get; private set; }
        internal long P95 { get; private set; }
        internal long P99 { get; private set; }
        internal double Average => Count == 0 ? 0 : sum / Count;
        internal double StandardDeviation => Count == 0 ? 0 : Math.Sqrt(Math.Max(0, sumSquares / Count - Average * Average));
        internal double AverageBytes => Count == 0 ? 0 : bytes / (double)Count;
        internal double ErrorRate => Count == 0 ? 0 : Failures / (double)Count;
        private double Seconds => minStart < maxEnd ? ((double)maxEnd - minStart) / 1000 : 0;
        internal double Throughput => Seconds == 0 ? 0 : Count / Seconds;
        internal double ReceivedKb => Seconds == 0 ? 0 : bytes / Seconds / 1024;
        internal double SentKb => Seconds == 0 ? 0 : sentBytes / Seconds / 1024;

        internal void Add(JtlSample sample, long? start, long? end)
        {
            long count = sample.Count;
            long elapsed = sample.Elapsed;
            long normalized = elapsed / count;
            distribution[normalized] = distribution.GetValueOrDefault(normalized) + count;
            Count += count;
            Failures += sample.Failures;
            Min = Math.Min(Min, normalized);
            Max = Math.Max(Max, normalized);
            sum += elapsed;
            sumSquares += (double)elapsed * elapsed / count;
            bytes += sample.Number("bytes") ?? 0;
            sentBytes += sample.Number("sentBytes") ?? 0;
            if (start is long first && end is long last)
            {
                minStart = Math.Min(minStart, first);
                maxEnd = Math.Max(maxEnd, last);
            }
        }

        internal void Complete()
        {
            if (Count == 0)
            {
                Min = 0;
                return;
            }
            double[] percentiles = [0.50, 0.90, 0.95, 0.99];
            long[] values = new long[percentiles.Length];
            int index = 0;
            long cumulative = 0;
            foreach ((long elapsed, long count) in distribution.OrderBy(pair => pair.Key))
            {
                cumulative += count;
                while (index < values.Length && cumulative >= Math.Floor(Count * percentiles[index] + 0.5))
                {
                    values[index++] = elapsed;
                }
                if (index == values.Length)
                {
                    break;
                }
            }
            (Median, P90, P95, P99) = (values[0], values[1], values[2], values[3]);
            distribution.Clear();
        }
    }

    internal sealed class Interval
    {
        private double totalElapsed;

        internal long SampleCount { get; private set; }
        internal double Average => totalElapsed / SampleCount;

        internal void Add(JtlSample sample)
        {
            totalElapsed += sample.Elapsed;
            SampleCount += sample.Count;
        }
    }
}
