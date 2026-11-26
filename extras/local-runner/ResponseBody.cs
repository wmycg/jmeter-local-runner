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

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace JMeter.LocalRunner;

internal static class ResponseBody
{
    internal enum Format { Text, JSON, XML }

    private const int PreviewLimit = 256 * 1024;
    private const int MaxDepth = 64;
    private static readonly JsonSerializerOptions JsonPreview = new()
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly XmlReaderSettings XmlPreview = new()
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = PreviewLimit
    };

    internal static (string Text, string Status) Render(string body, Format format)
    {
        if (body.Length == 0)
        {
            return ("", "No response body recorded");
        }
        if (body.Length > PreviewLimit)
        {
            // Do not split a UTF-16 surrogate pair at the preview boundary.
            int limit = char.IsHighSurrogate(body[PreviewLimit - 1]) ? PreviewLimit - 1 : PreviewLimit;
            return (body[..limit], "Partial text preview");
        }
        if (format == Format.Text)
        {
            return (body, "");
        }
        try
        {
            string preview = format == Format.JSON ? FormatJson(body) : FormatXml(body);
            return preview.Length <= PreviewLimit ? (preview, "") : (body, "Formatted response exceeds preview limit");
        }
        catch (Exception error) when (error is JsonException or XmlException)
        {
            return (body, $"Unable to format as {format}. Showing text.");
        }
    }

    private static string FormatJson(string body)
    {
        // A saved body can retain a leading byte-order mark.
        using JsonDocument document = JsonDocument.Parse(body.AsMemory(body[0] == '\uFEFF' ? 1 : 0),
            new JsonDocumentOptions { MaxDepth = MaxDepth });
        return JsonSerializer.Serialize(document.RootElement, JsonPreview).ReplaceLineEndings();
    }

    private static string FormatXml(string body)
    {
        string source = body[0] == '\uFEFF' ? body[1..] : body;
        using (var reader = XmlReader.Create(new StringReader(source), XmlPreview))
        {
            while (reader.Read())
            {
                if (reader.Depth >= MaxDepth)
                {
                    throw new XmlException("Response nesting exceeds the preview depth limit.");
                }
            }
        }

        using var documentReader = XmlReader.Create(new StringReader(source), XmlPreview);
        XDocument document = XDocument.Load(documentReader);
        string content = document.ToString();
        return document.Declaration is { } declaration ? declaration + Environment.NewLine + content : content;
    }
}
