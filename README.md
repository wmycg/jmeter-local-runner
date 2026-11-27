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

A Windows desktop for JMeter that keeps the load engine out of the UI process.
The desktop is built with Windows Forms. Each test runs in a separate,
headless Java process, so Swing painting, event handling, and UI garbage
collection do not run in the load-test JVM.

The goal is to keep the familiar test-plan workflow while making desktop
live monitoring optional during a run.

## What changed

- **No Swing desktop in the engine.** JMeter's Swing windows, component
  editors, and visualizers have been removed from this fork, along with
  Swing-only dependencies. The load engine does not load the old desktop UI.
- **A process boundary around the test.** Windows Forms draws the desktop in
  its own .NET process. The JMeter engine runs separately as a headless JVM.
  UI rendering and Java UI garbage collection are outside the engine process.
- **Optional live metrics.** When enabled, the engine maintains striped
  counters and publishes aggregate throughput, response-time, error, and
  sample-count metrics every two seconds. The desktop retains at most 300
  chart points instead of repeatedly parsing and redrawing the full JTL.
- **An off switch for peak runs.** Clear **Run > Collect Live Metrics** before
  starting a test to skip the additional live-metrics collector. The engine
  still writes any configured JTL results.
- **The existing JMX format and engine components remain.** Plans run through
  JMeter's Java engine. The desktop edits supported fields and provides raw
  JMX editing for properties without a dedicated form.

The UI and load generator still share the machine's CPU, memory, storage, and
network. Process separation keeps Windows Forms drawing, desktop event
handling, and Java Swing UI garbage collection out of the load-test JVM. It
does not reserve hardware for the engine. For peak-capacity measurements,
disable live metrics and unnecessary listeners.

## Quick start

Download the [Windows x64 preview release](https://github.com/wmycg/jmeter-local-runner/releases/tag/v0.1.0-preview.1),
then verify the ZIP with its adjacent `.sha256` file. Extract it and run
`bin\jmeter.bat`. Open a `.jmx` file or create a plan, then select **Start**.

The ZIP includes Microsoft OpenJDK 17 and a self-contained .NET 8 desktop.
No machine-wide Java or .NET installation is required. Drop a JMX file on
`bin\jmeter-t.cmd` to open it in the desktop.

## Desktop workflow

The Windows console supports test-plan editing, HTTP(S) recording, cURL
import, function preview, remote runs, live metrics, JTL result inspection,
logs, and HTML dashboard generation. See the
[desktop guide](extras/local-runner/README.md) for details.

The engine also remains usable from the command line:

```powershell
.\bin\jmeter.bat -n -t plan.jmx -l results.jtl
.\bin\jmeter.bat -g results.jtl -o report
```

Linux and macOS continue to use the JMeter CLI with Java 17 or newer.

## Compatibility

Existing JMX plans continue to use their engine components. Install required
plugin JARs in the engine's `lib/ext` directory. Plugins that depended on
interactive Swing panels need a native form or raw JMX workflow. Some
specialized editors and legacy visualizers do not yet have dedicated desktop
views.

Plugins implementing the removed `ReplaceableController` API must migrate to
`org.apache.jmeter.control.PlanReplaceableController` and be rebuilt. See the
[desktop guide](extras/local-runner/README.md#plugin-forms) for native
plugin form descriptors.

## Build

The default Gradle build toolchain uses JDK 21 and targets Java 17. Windows
desktop development also requires the .NET 8 SDK.

```sh
./gradlew --quiet classes style
./gradlew --quiet :src:dist:distZip
```

On Windows, run `gradlew.bat :src:dist:runGui` to build and launch the desktop.

## Project and licensing

This is an independent fork of [Apache JMeter](https://github.com/apache/jmeter).
See [LICENSE](LICENSE) and [NOTICE](NOTICE) for licensing and attribution.
The Windows ZIP includes separate licenses and notices for its bundled runtimes.
