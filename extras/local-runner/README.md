<!--
Licensed to the Apache Software Foundation (ASF) under one or more
contributor license agreements.  See the NOTICE file distributed with
this work for additional information regarding copyright ownership.
The ASF licenses this file to you under the Apache License, Version 2.0
(the "License"); you may not use this file except in compliance with
the License.  You may obtain a copy of the License at

    http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
-->

# JMeter Local Runner

Create, edit, and run JMeter test plans on the same Windows machine.
The Windows Forms desktop and the headless JMeter JVM run as separate
processes, keeping Java desktop rendering and Swing UI garbage collection
outside the load-test process. During a run, the Live tab plots aggregate
summaries published every two seconds and retains at most 300 chart points.
Disable **Run > Collect Live Metrics** to skip the additional metrics collector.
The HTML report is generated on demand after the process exits.

## Run

The Windows x64 desktop ZIP includes OpenJDK and a self-contained console.
Extract the ZIP, then run `bin\jmeter.bat` or `bin\jmeterw.cmd`.
From a source checkout with the .NET SDK installed, build and launch it with:

```powershell
.\gradlew.bat --quiet :src:dist:publishWindowsDesktop
.\bin\jmeter.bat
```

The runner detects a launcher in the repository's `bin` directory or a
single distribution under `local`. Use **File > JMeter engine** to select
another distribution's `bin/ApacheJMeter.jar`.

Use **Open** to load a `.jmx` or **New** to start with a blank test plan.
The toolbar and test plan tree use the original JMeter icons. The HTTP request
editor groups settings into **Basic** and **Advanced** tabs.
Select a node to edit its fields. Use **Add** or right-click a node to insert
elements, reorder siblings, or remove elements. **File** also offers templates
and plan merging. **Edit** offers undo and redo. **Search** finds elements by
name or type. **Edit JMX** opens the node's XML for nested properties and
components without a dedicated editor. The JMeter distribution used to run a
plan must include its required plugins. Plugins can supply native forms using
the descriptor below.

Use the toolbar to undo, redo, cut, copy, paste, expand, collapse, or find
elements. **Edit** and the tree menu also offer duplicate and branch export.
**Tools** offers a function helper with a preview and test plan schematic export.

**Start** saves pending edits before launching JMeter. **Shutdown** lets JMeter
finish its current samples. **Stop Now** interrupts active samples.
**Run** also offers timer-free execution and validation with the JMeter
distribution built from this repository, and remote runs with existing JMeter servers.
**Live** shows throughput, average response time, error rate, and total completed
samples. The engine publishes a compact summary every two seconds, and graphs
retain the latest 300 points. Live metrics require a JMeter distribution built
from this repository. For remote runs, the charts reflect samples received by
the client, which can arrive in batches. Clear **Run > Collect Live Metrics**
before starting a run to disable live statistics collection.
After the test exits, **Results** opens the sample table and tree, summary and
aggregate reports, and response time and aggregate graphs. Use **View > Open
results file** to inspect an existing CSV or XML JTL, or open a configured JTL
from a listener node. The sample table and tree use pages of up to 500 records.
Request and response details are available when saved in the source XML JTL.
Use **Result save options** on a listener to choose the fields it writes.
**Report** generates and opens the HTML dashboard. **Log** shows the end of the
JMeter log during and after the run. **Folder** opens the run's folder under
`%LOCALAPPDATA%\JMeter\LocalRunner\runs`. Each run has a separate CSV JTL and log.

## Record a test

Add an **HTTP(S) Test Script Recorder** and a destination such as a **Recording
Controller** under a thread group. Select the recorder, set its port and
filters, then click **Start recording** and choose the target. Use the loopback
proxy address in the status bar to record traffic from your browser. For HTTPS,
configure the browser to trust the JMeter recorder CA for the session. The
default generated certificate is `bin/ApacheJMeterTemporaryRootCA.crt` in the
selected JMeter distribution. Remove the CA from the browser's trust store
when recording is finished.

Use **Run > Stop Recording** to import the captured nodes into the target.
The import is one undoable edit. Recording uses a separate JVM and requires
the distribution built from this repository. Put recorder-specific
configuration, variables, or timer templates directly under the recorder node.

## Plugin forms

Install a `*.jmeter-ui.json` descriptor in the selected JMeter distribution's
`lib/ext` directory alongside the plugin. Restart the desktop console or
reselect the distribution. **Add > Plugin components** lists the registered
components. Match `type` and `gui` to the JMX element name and its `guiclass`
attribute. The supported field kinds are `text`, `boolean`, `multiline`,
`password`, `file`, and `choice`. A choice field takes a `choices` array of
objects with `label` and `value` keys. Defaults are strings.

```json
{
  "type": "com.example.jmeter.ExampleSampler",
  "gui": "com.example.jmeter.ExampleSamplerGui",
  "label": "Example Sampler",
  "group": "Samplers",
  "fields": [
    { "label": "Host", "key": "example.host", "kind": "text", "default": "localhost" },
    { "label": "Connect securely", "key": "example.tls", "kind": "boolean", "default": "true" }
  ]
}
```

These descriptors edit property values in the test plan. Plugin-specific
interactive editors and complex properties require dedicated forms.
Controllers that resolve other plan branches can implement
`org.apache.jmeter.control.PlanReplaceableController`. This is the controller
API used by the Windows console's headless engine.

## Engine settings

The runner uses `JAVA_HOME` when it points to a Java installation. Otherwise,
it looks for Java bundled with the selected engine or the desktop installation,
then for `java.exe` on `PATH`.
The batch launchers load `bin\setenv.bat`. The console forwards `HEAP`, `GC_ALGO`,
`VERBOSE_GC`, `JMETER_LANGUAGE`, `RUN_IN_DOCKER`, and `JVM_ARGS` to Java when set.
Set `JMETER_COMPLETE_ARGS` to use only `JVM_ARGS` in place of those options.
The Java launcher also reads `JAVA_TOOL_OPTIONS`. The Stop button becomes available when JMeter
announces its loopback shutdown port in the range 4445-4455.

Use a plan configured for load testing with unnecessary listeners disabled.
Result recording and any listeners configured in the plan still have the
usual cost. The control window and the JMeter process share machine resources.
