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

# JMeter Local Runner Windows Preview 1

## Installation

Extract the Windows x64 ZIP into a writable directory and run `bin\jmeter.bat`.
The ZIP includes OpenJDK and the .NET desktop runtime, so you can run the
console without installing either runtime. Keep the extracted directory
structure intact. You can also drop a JMX file on `bin\jmeter-t.cmd`.

## Changes

- Native Windows desktop with the familiar test plan tree, toolbar icons, and HTTP request layout.
- Local load tests run in a separate headless JVM. Start, stop, and view live
  throughput, latency, error rate, and sample counts from the desktop.
- Edit JMX plans, import cURL commands, record HTTP requests, view JTL results
  and logs, generate HTML reports, and preview JMeter functions.
- The Java Swing desktop and its launcher have been removed. Linux and macOS use the CLI.

## Migration

Existing JMX plans use their original engine components. Install any required
Java plugin JARs in `lib/ext`. The desktop supports plugin form descriptors
and raw JMX editing. Interactive Swing plugin panels require migration.
Plugins using the removed `ReplaceableController` must implement
`org.apache.jmeter.control.PlanReplaceableController` and be rebuilt.

Some specialized component editors, such as Compare Assertion table editing,
and legacy display tools still lack dedicated desktop controls. Use **Edit JMX**
for component settings that need direct XML editing.
The desktop and JVM share host resources. Turn off **Collect Live Metrics**
when measuring peak throughput.

This is an independent fork of Apache JMeter. See `LICENSE` and `NOTICE` for
upstream attribution. Each bundled runtime carries its own license and notices.

The Windows preview bundles [Microsoft Build of OpenJDK 17.0.18+8-LTS][jdk-binary]
(Microsoft-13106358) and .NET 8.0.26. The [corresponding OpenJDK source][jdk-source]
is also available as `microsoft-openjdk-17.0.18-source.tar.gz` among the release
assets.

[jdk-binary]: https://aka.ms/download-jdk/microsoft-jdk-17.0.18-windows-x64.zip
[jdk-source]: https://github.com/microsoft/openjdk-jdk17u/tree/dae293977932b04f184aff333d53d903f4752e10
