@echo off
rem
rem Licensed to the Apache Software Foundation (ASF) under one or more
rem contributor license agreements.  See the NOTICE file distributed with
rem this work for additional information regarding copyright ownership.
rem The ASF licenses this file to you under the Apache License, Version 2.0
rem (the "License"); you may not use this file except in compliance with
rem the License.  You may obtain a copy of the License at
rem
rem http://www.apache.org/licenses/LICENSE-2.0
rem
rem Unless required by applicable law or agreed to in writing, software
rem distributed under the License is distributed on an "AS IS" BASIS,
rem WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
rem See the License for the specific language governing permissions and
rem limitations under the License.
rem

rem   =====================================================
rem   Environment variables that can be defined externally:
rem
rem   Do not set the variables in this script. Instead put them into a script
rem   setenv.bat in JMETER_HOME/bin to keep your customizations separate.
rem
rem   JMETER_BIN  - JMeter bin directory (must end in \)
rem
rem   JMETER_COMPLETE_ARGS - if set indicates that JVM_ARGS is to be used exclusively instead
rem                 of adding other options like HEAP or GC_ALGO
rem
rem   JMETER_HOME - installation directory. Will be guessed from location of jmeter.bat
rem
rem   JAVA_HOME   - overrides the bundled Java runtime or Java on PATH
rem
rem   JM_LAUNCH   - java.exe (default), javaw.exe, or an explicit executable
rem
rem   JM_START    - set this to 'start ""' to launch JMeter in a separate window
rem                 this is used by the jmeterw.cmd script.
rem
rem   JVM_ARGS    - (Optional) Java options used when starting JMeter, e.g. -Dprop=val
rem                 Defaults to '-Duser.language="en" -Duser.region="EN"'
rem
rem   GC_ALGO     - (Optional) JVM garbage collector options
rem                 Defaults to '-XX:+UseG1GC -XX:MaxGCPauseMillis=100 -XX:G1ReservePercent=20'
rem
rem   HEAP        - (Optional) JVM memory settings used when starting JMeter
rem                 Defaults to '-Xms1g -Xmx1g -XX:MaxMetaspaceSize=256m'
rem
rem   =====================================================

setlocal

rem Use the installation containing this launcher, even from another JMeter checkout.
if not defined JMETER_HOME for %%I in ("%~dp0..") do set "JMETER_HOME=%%~fI"

if exist "%JMETER_HOME%\bin\jmeter.bat" goto okHome
>&2 echo The JMETER_HOME environment variable is not defined correctly
exit /b 1
:okHome

rem Get standard environment variables
if exist "%JMETER_HOME%\bin\setenv.bat" call "%JMETER_HOME%\bin\setenv.bat"

rem Launch the installed Windows desktop directly when no arguments are supplied.
if not "%~1" == "" goto javaLaunch
set "DESKTOP=%JMETER_HOME%\bin\local-runner\JMeter.LocalRunner.exe"
if not exist "%DESKTOP%" (
    >&2 echo The JMeter desktop is missing. Use the Windows x64 distribution or build :src:dist:publishWindowsDesktop.
    exit /b 1
)
start "Apache JMeter" "%DESKTOP%"
exit /b %ERRORLEVEL%

:javaLaunch

call "%JMETER_HOME%\bin\find-java.bat"
if not defined JM_LAUNCH set "JM_LAUNCH=java.exe"
if /i "%JM_LAUNCH%" == "java.exe" set "JM_LAUNCH=%JMETER_JAVA%"
if /i "%JM_LAUNCH%" == "javaw.exe" set "JM_LAUNCH=%JMETER_JAVAW%"

if not defined JMETER_LANGUAGE (
    rem Set language
    rem Default to en_EN
    set JMETER_LANGUAGE=-Duser.language="en" -Duser.region="EN"
)

rem Minimal version to run JMeter
set MINIMAL_VERSION=17


rem Optimized GC logging for Java 17 with structured output and performance analysis
rem Uncomment to enable comprehensive GC logging with rotation and detailed metrics
rem set VERBOSE_GC=-Xlog:gc,gc+heap,gc+regions,gc+refine,gc+phases:gc_jmeter_%%p_%%t.log:time,level,tags:filecount=5,filesize=50M

rem Alternative: Minimal GC logging for production (uncomment if needed)
rem set VERBOSE_GC=-Xlog:gc:gc_jmeter_%%p.log:time


rem Module access for modern Java versions (required for JMeter components)
set JAVA_OPTS=--add-opens=java.base/java.lang=ALL-UNNAMED --add-opens=java.base/java.lang.invoke=ALL-UNNAMED --add-opens=java.base/java.lang.reflect=ALL-UNNAMED --add-opens=java.base/java.util=ALL-UNNAMED --add-opens=java.base/java.text=ALL-UNNAMED

set "JAVAVER="
for /f "tokens=1,2" %%g in ('call "%JMETER_JAVA%" --version') do (
    if "%%g" == "openjdk" set "JAVAVER=%%h"
    if "%%g" == "java" set "JAVAVER=%%h"
)
if not defined JAVAVER (
    >&2 echo Unable to determine the Java version. JMeter requires Java %MINIMAL_VERSION% or later.
    exit /b 2
)

rem Extract major version number from Java version string
for /f "delims=.-+ tokens=1" %%v in ("%JAVAVER%") do (
    set current_major=%%v
)

if %current_major% LSS %MINIMAL_VERSION% (
    >&2 echo Java %JAVAVER% is too old. JMeter requires Java %MINIMAL_VERSION% or later.
    exit /b 3
)

if not defined JMETER_BIN (
    set "JMETER_BIN=%JMETER_HOME%\bin\"
)

rem The following link describes the -XX options:
rem http://docs.oracle.com/javase/8/docs/technotes/tools/unix/java.html

if not defined HEAP (
    rem See the unix startup file for the rationale of the following parameters,
    rem including some tuning recommendations
    set HEAP=-Xms1g -Xmx1g -XX:MaxMetaspaceSize=256m
)

rem Legacy GC verbose options removed (Java 8/9 support discontinued)
if not defined GC_ALGO (
    set GC_ALGO=-XX:+UseG1GC -XX:MaxGCPauseMillis=100 -XX:G1ReservePercent=20
)

set SYSTEM_PROPS=-Djava.security.egd=file:/dev/urandom

rem Always dump on OOM (does not cost anything unless triggered)
set DUMP=-XX:+HeapDumpOnOutOfMemoryError

rem Docker support for Java 17+
rem Modern container memory detection is automatic in Java 17+
rem set RUN_IN_DOCKER=-XX:+UseContainerSupport

rem Collect the settings defined above
if not defined JMETER_COMPLETE_ARGS (
    set ARGS=%JAVA_OPTS% %DUMP% %HEAP% %VERBOSE_GC% %GC_ALGO% %SYSTEM_PROPS% %JMETER_LANGUAGE% %RUN_IN_DOCKER%
) else (
    set ARGS=
)

if "%JM_START%" == "start" (
    set JM_START=start "Apache_JMeter"
)

%JM_START% "%JM_LAUNCH%" %ARGS% %JVM_ARGS% -jar "%JMETER_BIN%ApacheJMeter.jar" %*
exit /b %ERRORLEVEL%
