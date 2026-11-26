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

namespace JMeter.LocalRunner;

internal static class PlanSchematic
{
    internal static async Task ShowAsync(Form owner, JmxPlan plan, string? planPath, string launcher, Action<string> showStatus)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Export test plan schematic",
            Filter = "HTML files (*.html)|*.html",
            DefaultExt = "html",
            FileName = Path.GetFileName(planPath ?? "Test Plan") + ".html",
            InitialDirectory = Path.GetDirectoryName(planPath)
        };
        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return;
        }

        string output = dialog.FileName;
        if (string.Equals(output, planPath, StringComparison.OrdinalIgnoreCase))
        {
            showStatus("Choose a different file for the schematic.");
            return;
        }

        try
        {
            DirectoryInfo folder = Directory.CreateTempSubdirectory("jmeter-schematic-");
            try
            {
                string snapshot = Path.Combine(folder.FullName, "plan.jmx");
                plan.Save(snapshot);
                showStatus("Generating schematic...");
                var worker = new JMeterProcess(launcher);
                JMeterProcess.ExitResult result = await worker.SchematicAsync(snapshot, output, folder.FullName);
                showStatus(result.Succeeded ? $"Schematic saved to {output}" : result.ErrorMessage);
            }
            finally
            {
                folder.Delete(recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            showStatus(error.Message);
        }
    }
}
