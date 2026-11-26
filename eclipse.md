![Apache JMeter logo](https://jmeter.apache.org/images/logo.svg)

## Launching Apache JMeter from Eclipse

On Windows, use the Gradle task `runGui` to start the native JMeter desktop.
Use a Java Application launch to debug the Java engine from Eclipse.

These instructions assume you have configured Eclipse to use the classpath
as suggested in [CONTRIBUTING.md](CONTRIBUTING.md).

## Launching from Eclipse

1. Create a new `Java Application` launch configuration
1. Use `dist` for `Project`
1. Use `org.apache.jmeter.NewDriver` for the main class
1. On the arguments tab use the following for `Working Directory`: `${workspace_loc:jmeter/bin}`
1. Add `-n -t test.jmx` to `Program arguments` using the path to your test plan
