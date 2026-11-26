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

rem Share the Java executable selection among Windows launchers.
set "JMETER_JAVA=java.exe"
set "JMETER_JAVAW=javaw.exe"
if defined JAVA_HOME if exist "%JAVA_HOME%\bin\java.exe" (
    set "JMETER_JAVA=%JAVA_HOME%\bin\java.exe"
    set "JMETER_JAVAW=%JAVA_HOME%\bin\javaw.exe"
    exit /b 0
)
if exist "%~dp0..\runtime\java\bin\java.exe" (
    set "JMETER_JAVA=%~dp0..\runtime\java\bin\java.exe"
    set "JMETER_JAVAW=%~dp0..\runtime\java\bin\javaw.exe"
)
