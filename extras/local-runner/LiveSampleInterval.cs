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

namespace JMeter.LocalRunner;

internal readonly record struct LiveSampleInterval(long Elapsed, long Duration, long Samples, long Errors, long SampleTime)
{
    private const string Prefix = "JMETER_LIVE_V1 ";

    public double Rate => Samples * 1000d / Duration;
    public double? Average => Samples == 0 ? null : (double)SampleTime / Samples;
    public double? ErrorRate => Samples == 0 ? null : Errors * 100d / Samples;

    public static LiveSampleInterval? Parse(string line)
    {
        if (!line.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        string[] fields = line[Prefix.Length..].Split(',');
        if (fields.Length != 5)
        {
            return null;
        }

        Span<long> values = stackalloc long[5];
        for (int index = 0; index < values.Length; index++)
        {
            if (!long.TryParse(fields[index], NumberStyles.None, CultureInfo.InvariantCulture, out values[index]))
            {
                return null;
            }
        }
        return values[1] > 0 && values[0] >= values[1] && values[3] <= values[2]
            ? new LiveSampleInterval(values[0], values[1], values[2], values[3], values[4])
            : null;
    }
}
