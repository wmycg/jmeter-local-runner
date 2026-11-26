# JMeter Local Runner

An independent fork of Apache JMeter with a Windows Forms desktop and a
separate headless JVM. The console keeps the JMeter plan tree, toolbar icons,
and JMX format.

## Quick start

1. Download the Windows x64 ZIP and its SHA-256 file from this repository's
   Releases page.
2. Extract the ZIP into a writable directory and double-click
   `bin\jmeter.bat`. The ZIP includes OpenJDK and the .NET desktop runtime.
3. Open a `.jmx` or create a plan, then choose **Start**. Watch throughput,
   response time, and errors in **Live**. After the test, choose **Results**
   to inspect the JTL or **Report** to generate the HTML dashboard.

You can also drop a JMX file on `bin\jmeter-t.cmd` to open it.

[Desktop guide](extras/local-runner/README.md) |
[Release notes](RELEASE_NOTES.md)

## Desktop and engine

The console supports plan editing, HTTP(S) recording, cURL import, function
preview, remote runs, and result inspection. The load engine runs in a
separate JVM and sends aggregate snapshots every two seconds. Use
**Run > Collect Live Metrics** to control collection.

Some specialized component editors use **Edit JMX** for settings without a
dedicated form. Swing plugin panels require migration. See the
[desktop guide](extras/local-runner/README.md#plugin-forms) for plugin
descriptors and the release notes for compatibility details.

The Java engine supports HTTP, JDBC, FTP, LDAP, JMS, mail, TCP, and other
JMeter protocols. Install any drivers and plugin JARs required by your plan
in the engine distribution.

## Command line

On Windows, the same ZIP provides command-line operation.

```powershell
.\bin\jmeter.bat -n -t plan.jmx -l results.jtl
.\bin\jmeter.bat -g results.jtl -o report
```

On Linux and macOS, use `bin/jmeter -n -t plan.jmx -l results.jtl` from a
binary distribution with Java 17 or newer installed. See `docs/index.html`
in a binary distribution for the engine manual.

## Build from source

The default Gradle build toolchain uses JDK 21 and targets Java 17. See
[gradle.md](gradle.md) for build tasks and configuration.

```sh
./gradlew --quiet classes style
./gradlew --quiet :src:dist:distZip
```

On Windows, install the .NET 8 SDK and run
`.\gradlew.bat :src:dist:runGui` to build and launch the desktop.

## Issues and upstream

Open an issue in this fork for desktop or distribution problems. Include the
release version, Windows version, and steps to reproduce. Remove secrets
from any plans and logs you attach.

Apache JMeter is developed by the Apache Software Foundation. For problems
that also reproduce upstream, see [Apache JMeter issue tracking](https://jmeter.apache.org/issues.html)
and the [upstream repository](https://github.com/apache/jmeter).

## Contributors

- [wmycg](https://github.com/wmycg) maintains this fork.
- OpenAI Codex assisted with the Windows console, headless engine integration,
  testing, and release packaging.

## Licensing and legal information

See [LICENSE](LICENSE) and [NOTICE](NOTICE) for project licensing and
upstream attribution. The Windows ZIP includes separate licenses and notices
for the bundled runtimes.

## Upstream Apache JMeter Cryptographic Software Notice

This distribution may include software that has been designed for use
with cryptographic software. The country in which you currently reside
may have restrictions on the import, possession, use, and/or re-export
to another country, of encryption software. BEFORE using any encryption
software, please check your country's laws, regulations and policies
concerning the import, possession, or use, and re-export of encryption
software, to see if this is permitted. See <https://www.wassenaar.org/>
for more information.

The U.S. Government Department of Commerce, Bureau of Industry and
Security (BIS), has classified this software as Export Commodity
Control Number (ECCN) 5D002.C.1, which includes information security
software using or performing cryptographic functions with asymmetric
algorithms. The form and manner of this Apache Software Foundation
distribution makes it eligible for export under the License Exception
ENC Technology Software Unrestricted (TSU) exception (see the BIS
Export Administration Regulations, Section 740.13) for both object
code and source code.

The following provides more details on the included software that
may be subject to export controls on cryptographic software:

Apache JMeter interfaces with the
Java Secure Socket Extension (JSSE) API to provide

- HTTPS support

Apache JMeter interfaces (via Apache HttpClient4) with the
Java Cryptography Extension (JCE) API to provide

- NTLM authentication

Apache JMeter does not include any implementation of JSSE or JCE.



### Third party notices

* Notice for mxparser:

  >  This product includes software developed by the Indiana
  >  University Extreme! Lab.  For further information please visit
  >  http://www.extreme.indiana.edu/
