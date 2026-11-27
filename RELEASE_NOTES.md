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

# JMeter Local Runner 0.1.0 Preview 1

A Windows desktop for JMeter with a separate headless load-engine process.
The desktop UI runs on Windows Forms, outside the JVM that generates load.

Download the Windows x64 ZIP and its SHA-256 checksum from this release.
The ZIP includes Microsoft OpenJDK 17 and the .NET 8 desktop runtime.

## Performance-focused changes

- Removed the Swing desktop, Swing-bound component editors, and legacy Swing
  visualizers from the Java engine distribution.
- Moved the desktop window, plan tree, editing workflow, and charts to a
  separate Windows Forms process.
- Added optional striped live-metrics counters. The engine publishes
  aggregates every two seconds, and the desktop retains at most 300 chart
  points instead of continually parsing or redrawing the full JTL.
- Added a **Collect Live Metrics** setting to disable live-stat collection for
  runs where the lowest monitoring overhead is preferred.
- Kept JMX plans and the Java load engine as the execution format and runtime.

The two processes still share the same host resources. Moving UI rendering out
of the load-test JVM removes Swing UI work and Java UI garbage collection from
that JVM, but does not eliminate the desktop's CPU, memory, or I/O use on the
machine. Disable live metrics and unnecessary listeners when measuring peak
capacity.

For local operation, extract the ZIP and run `bin\jmeter.bat`. Drop a JMX file
on `bin\jmeter-t.cmd` to open it in the desktop. The [desktop guide](extras/local-runner/README.md)
covers plan editing, recording, engine settings, and results.

## Included desktop features

- Edit test plans with the familiar tree and toolbar icons.
- Record HTTP(S) traffic and import cURL commands.
- Preview JMeter functions and export a test-plan schematic.
- Run tests locally or remotely, view live metrics and logs, inspect JTL
  results, and generate HTML dashboards.
- Start from a portable Windows x64 ZIP with Microsoft OpenJDK 17 and the
  .NET 8 desktop runtime included.

## Compatibility notes

Existing JMX plans continue to use their engine components. Plugins with
Swing-only panels and specialized legacy editors need migration or direct JMX
editing. Some legacy visualizers do not yet have dedicated desktop views.
Plugins using the removed `ReplaceableController` API must migrate to
`org.apache.jmeter.control.PlanReplaceableController` and be rebuilt.
