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

namespace JMeter.LocalRunner;

internal sealed partial class BuiltInEditors
{
    private static readonly Field[] ScriptFields =
    [
        new("Script language", "scriptLanguage", "groovy", NewValue: "groovy"),
        new("Script file", "filename", File: true),
        new("Parameters", "parameters"),
        new("Inline script", "script", Multiline: true),
        Choice("Cache compiled script", "cacheKey", "true", ("Yes", "true"), ("No", "false"))
            with { NewValue = "true" }
    ];

    private static readonly Field[] JdbcRequestFields =
    [
        new("Connection pool variable", "dataSource"),
        Choice("Query type", "queryType", "Select Statement", "Select Statement", "Update Statement",
            "Callable Statement", "Prepared Select Statement", "Prepared Update Statement", "Commit",
            "Rollback", "AutoCommit(false)", "AutoCommit(true)") with { NewValue = "Select Statement" },
        new("SQL query", "query", Multiline: true),
        new("Parameter values", "queryArguments"),
        new("Parameter types", "queryArgumentsTypes"),
        new("Variable names", "variableNames"),
        new("Result variable name", "resultVariable"),
        new("Query timeout (seconds)", "queryTimeout"),
        new("Limit result rows", "resultSetMaxRows"),
        Choice("Result set handling", "resultSetHandler", "Store as String", "Store as String",
            "Store as Object", "Count Records") with { NewValue = "Store as String" }
    ];

    private static readonly Field[] HttpFields =
    [
        new("Implementation", "HTTPSampler.implementation"),
        new("HTTP version", "HTTPSampler.httpVersion"),
        Flag("Redirect automatically", "HTTPSampler.auto_redirects"),
        Flag("Use multipart/form-data", "HTTPSampler.DO_MULTIPART_POST"),
        Flag("Browser-compatible multipart headers", "HTTPSampler.BROWSER_COMPATIBLE_MULTIPART"),
        Flag("Retrieve embedded resources", "HTTPSampler.image_parser"),
        Flag("Parallel embedded downloads", "HTTPSampler.concurrentDwn"),
        new("Parallel downloads", "HTTPSampler.concurrentPool", "6"),
        new("Embedded URLs to include", "HTTPSampler.embedded_url_re"),
        new("Embedded URLs to exclude", "HTTPSampler.embedded_url_exclude_re"),
        Flag("Save response as MD5", "HTTPSampler.md5"),
        Choice("Source address type", "HTTPSampler.ipSourceType", "0", ("IP address or host", "0"),
            ("Interface", "1"), ("Interface IPv4", "2"), ("Interface IPv6", "3")) with { Tag = "intProp" },
        new("Source address", "HTTPSampler.ipSource"),
        new("Proxy scheme", "HTTPSampler.proxyScheme"),
        new("Proxy host", "HTTPSampler.proxyHost"),
        new("Proxy port", "HTTPSampler.proxyPort"),
        new("Proxy username", "HTTPSampler.proxyUser"),
        new("Proxy password", "HTTPSampler.proxyPass", Password: true)
    ];

    private static Field[]? Fields(string type) => type switch
    {
        "TestPlan" =>
        [
            Flag("Functional test mode", "TestPlan.functional_mode"),
            new("Classpath entries", "TestPlan.user_define_classpath")
        ],
        "ThreadGroup" or "SetupThreadGroup" or "PostThreadGroup" =>
        [
            new("Number of threads", "ThreadGroup.num_threads", "1"),
            new("Ramp-up (seconds)", "ThreadGroup.ramp_time", "1"),
            Choice("On sample error", "ThreadGroup.on_sample_error", "continue", ErrorActions),
            Flag("Delay thread creation until needed", "ThreadGroup.delayedStart"),
            Flag("Specify thread lifetime", "ThreadGroup.scheduler"),
            new("Duration (seconds)", "ThreadGroup.duration"),
            new("Startup delay (seconds)", "ThreadGroup.delay"),
            Flag("Same user on each iteration", "ThreadGroup.same_user_on_next_iteration", true)
        ],
        "OpenModelThreadGroup" =>
        [
            Choice("On sample error", "ThreadGroup.on_sample_error", "continue", ErrorActions),
            new("Schedule", "OpenModelThreadGroup.schedule", Multiline: true),
            new("Random seed", "OpenModelThreadGroup.random_seed")
        ],
        "IfController" =>
        [
            new("Condition", "IfController.condition", Multiline: true),
            Flag("Evaluate for every child", "IfController.evaluateAll"),
            Flag("Interpret condition as a variable expression", "IfController.useExpression", newValue: true)
        ],
        "WhileController" => [new("Condition", "WhileController.condition", Multiline: true)],
        "ForeachController" =>
        [
            new("Input variable prefix", "ForeachController.inputVal"),
            new("Start index (exclusive)", "ForeachController.startIndex"),
            new("End index (inclusive)", "ForeachController.endIndex"),
            new("Output variable name", "ForeachController.returnVal"),
            Flag("Separate prefix and index with _", "ForeachController.useSeparator", true, true)
        ],
        "TransactionController" =>
        [
            Flag("Generate parent sample", "TransactionController.parent"),
            Flag("Include timer and processor time", "TransactionController.includeTimers", true, false)
        ],
        "IncludeController" => [new("Test fragment file", "IncludeController.includepath", File: true)],
        "RunTime" => [new("Run time (seconds)", "RunTime.seconds", NewValue: "1")],
        "HTTPSamplerProxy" or "HttpDefaultsGui" => HttpFields,
        "CSVDataSet" =>
        [
            Choice("Sharing mode", "shareMode", "shareMode.all", ("All threads", "shareMode.all"),
                ("Current thread group", "shareMode.group"), ("Current thread", "shareMode.thread"))
        ],
        "CookieManager" =>
        [
            Flag("Clear cookies each iteration", "CookieManager.clearEachIteration"),
            Flag("Use Thread Group cookie reset setting", "CookieManager.controlledByThreadGroup"),
            Choice("Cookie policy", "CookieManager.policy", "standard", "standard", "standard-strict",
                "default", "ignoreCookies", "netscape", "best-match", "compatibility") with { NewValue = "standard" }
        ],
        "CacheManager" =>
        [
            Flag("Clear cache each iteration", "clearEachIteration"),
            Flag("Use Thread Group cache reset setting", "CacheManager.controlledByThread"),
            Flag("Honor Cache-Control and Expires", "useExpires", newValue: true),
            new("Maximum cache entries", "maxSize", "5000")
        ],
        "RandomVariableConfig" =>
        [
            new("Variable name", "variableName"),
            new("Output format", "outputFormat"),
            new("Minimum value", "minimumValue", "1", NewValue: "1"),
            new("Maximum value", "maximumValue"),
            new("Random seed", "randomSeed"),
            Flag("Per thread", "perThread")
        ],
        "DebugSampler" =>
        [
            Flag("JMeter variables", "displayJMeterVariables", true, true),
            Flag("JMeter properties", "displayJMeterProperties", newValue: false),
            Flag("System properties", "displaySystemProperties", newValue: false)
        ],
        "DebugPostProcessor" =>
        [
            Flag("Sampler properties", "displaySamplerProperties", true, true),
            Flag("JMeter variables", "displayJMeterVariables", true, true),
            Flag("JMeter properties", "displayJMeterProperties", newValue: false),
            Flag("System properties", "displaySystemProperties", newValue: false)
        ],
        "UniformRandomTimer" => RandomTimer("Random delay maximum (ms)", "100.0", "0"),
        "GaussianRandomTimer" => RandomTimer("Standard deviation (ms)", "100.0", "300"),
        "PoissonRandomTimer" => RandomTimer("Random delay mean (ms)", "100", "300"),
        "SyncTimer" =>
        [
            new("Simulated users to group", "groupSize", "0", NewValue: "0"),
            new("Timeout (ms)", "timeoutInMs", "0", NewValue: "0")
        ],
        "ConstantThroughputTimer" =>
        [
            new("Target throughput (samples/minute)", "throughput", "0.0", NewValue: "0.0"),
            Choice("Throughput calculation", "calcMode", "calcMode.1",
                ("This thread only", "calcMode.1"), ("All active threads", "calcMode.2"),
                ("All active threads in current thread group", "calcMode.3"),
                ("All active threads (shared)", "calcMode.4"),
                ("All active threads in current thread group (shared)", "calcMode.5"))
                with { NewValue = "calcMode.1" }
        ],
        "ResponseAssertion" =>
        [
            Choice("Field to test", "Assertion.test_field", "Assertion.response_data",
                ("Response body", "Assertion.response_data"), ("Response as document", "Assertion.response_data_as_document"),
                ("Response code", "Assertion.response_code"), ("Response message", "Assertion.response_message"),
                ("Response headers", "Assertion.response_headers"), ("Request headers", "Assertion.request_headers"),
                ("Request body", "Assertion.request_data"), ("URL", "Assertion.sample_label")),
            Flag("Ignore sample status", "Assertion.assume_success"),
            new("Custom failure message", "Assertion.custom_message")
        ],
        "DurationAssertion" => [new("Maximum duration (ms)", "DurationAssertion.duration")],
        "SizeAssertion" =>
        [
            Choice("Field to test", "Assertion.test_field", "SizeAssertion.response_network_size",
                ("Full response", "SizeAssertion.response_network_size"), ("Response headers", "SizeAssertion.response_headers"),
                ("Response body", "SizeAssertion.response_data"), ("Response code", "SizeAssertion.response_code"),
                ("Response message", "SizeAssertion.response_message"))
                with { NewValue = "SizeAssertion.response_network_size" },
            Choice("Comparison", "SizeAssertion.operator", "1", ("Equal", "1"), ("Not equal", "2"),
                ("Greater than", "3"), ("Less than", "4"), ("Greater than or equal", "5"), ("Less than or equal", "6"))
                with { Tag = "intProp", NewValue = "1" },
            new("Size (bytes)", "SizeAssertion.size")
        ],
        "JSONPathAssertion" =>
        [
            new("JSONPath expression", "JSON_PATH"),
            Flag("Check expected value", "JSONVALIDATION"),
            new("Expected value", "EXPECTED_VALUE"),
            Flag("Match as regular expression", "ISREGEX", true, false),
            Flag("Expect null", "EXPECT_NULL"),
            Flag("Invert assertion", "INVERT")
        ],
        "RegexExtractor" =>
        [
            Choice("Field to check", "RegexExtractor.useHeaders", "false", ("Response body", "false"),
                ("Body (unescaped)", "unescaped"), ("Body as document", "as_document"), ("Response headers", "true"),
                ("Request headers", "request_headers"), ("URL", "URL"), ("Response code", "code"),
                ("Response message", "message")),
            new("Reference name", "RegexExtractor.refname"),
            new("Regular expression", "RegexExtractor.regex"),
            new("Template", "RegexExtractor.template"),
            new("Match number", "RegexExtractor.match_number", "0"),
            new("Default value", "RegexExtractor.default"),
            Flag("Use empty default value", "RegexExtractor.default_empty_value")
        ],
        "JSONPostProcessor" =>
        [
            new("Variable names", "JSONPostProcessor.referenceNames"),
            new("JSONPath expressions", "JSONPostProcessor.jsonPathExprs"),
            new("Match numbers", "JSONPostProcessor.match_numbers", "0"),
            new("Default values", "JSONPostProcessor.defaultValues"),
            Flag("Compute concatenated results", "JSONPostProcessor.compute_concat")
        ],
        "XPath2Extractor" =>
        [
            new("Reference name", "XPathExtractor2.refname"),
            new("XPath query", "XPathExtractor2.xpathQuery", Multiline: true),
            new("Namespace declarations", "XPathExtractor2.namespaces", Multiline: true),
            new("Match number", "XPathExtractor2.matchNumber", "0"),
            new("Default value", "XPathExtractor2.default"),
            Flag("Return entire XPath fragment", "XPathExtractor2.fragment")
        ],
        "JSR223Sampler" or "JSR223Timer" or "JSR223Assertion" or "JSR223PreProcessor" or
            "JSR223PostProcessor" or "JSR223Listener" => ScriptFields,
        "JDBCSampler" or "JDBCPreProcessor" or "JDBCPostProcessor" => JdbcRequestFields,
        "DataSourceElement" or "JDBCDataSource" =>
        [
            new("Connection pool variable", "dataSource"),
            new("Database URL", "dbUrl"),
            new("JDBC driver class", "driver"),
            new("Username", "username"),
            new("Password", "password", Password: true),
            new("Connection properties", "connectionProperties"),
            new("Maximum connections", "poolMax", "0", NewValue: "0"),
            new("Maximum wait (ms)", "timeout", "10000", NewValue: "10000"),
            new("Idle cleanup interval (ms)", "trimInterval", "60000", NewValue: "60000"),
            Flag("Autocommit", "autocommit", true, true),
            Choice("Transaction isolation", "transactionIsolation", "DEFAULT", "DEFAULT", "TRANSACTION_NONE",
                "TRANSACTION_READ_UNCOMMITTED", "TRANSACTION_READ_COMMITTED", "TRANSACTION_REPEATABLE_READ",
                "TRANSACTION_SERIALIZABLE") with { NewValue = "DEFAULT" },
            new("Maximum prepared statements", "poolPreparedStatements", "-1"),
            Flag("Preinitialize pool", "preinit"),
            new("Initialization SQL", "initQuery", Multiline: true),
            Flag("Validate idle connections", "keepAlive", true, true),
            new("Maximum connection age (ms)", "connectionAge", "5000", NewValue: "5000"),
            new("Validation query", "checkQuery")
        ],
        _ => ProtocolFields(type)
    };

    private static Field[] RandomTimer(string rangeLabel, string range, string delay) =>
    [
        new(rangeLabel, "RandomTimer.range", NewValue: range),
        new("Constant delay (ms)", "ConstantTimer.delay", NewValue: delay)
    ];
}
