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

using System.Xml.Linq;

namespace JMeter.LocalRunner;

internal sealed partial class BuiltInEditors
{
    private static readonly Field[] LoginFields =
    [
        new("Username", "ConfigTestElement.username"),
        new("Password", "ConfigTestElement.password", Password: true)
    ];

    private static readonly Field[] TcpFields =
    [
        new("TCP client class", "TCPSampler.classname"),
        new("Server", "TCPSampler.server"),
        new("Port", "TCPSampler.port"),
        new("Connect timeout (ms)", "TCPSampler.ctimeout"),
        new("Response timeout (ms)", "TCPSampler.timeout"),
        Flag("Reuse connection", "TCPSampler.reUseConnection", true),
        new("SO_LINGER (seconds)", "TCPSampler.soLinger"),
        new("End-of-line byte", "TCPSampler.EolByte"),
        new("Request data", "TCPSampler.request", Multiline: true)
    ];

    private static readonly Field[] FtpFields =
    [
        new("Server", "FTPSampler.server"),
        new("Port", "FTPSampler.port"),
        new("Remote file", "FTPSampler.filename"),
        new("Local file", "FTPSampler.localfilename", File: true),
        new("Upload contents", "FTPSampler.inputdata", Multiline: true),
        Choice("Transfer direction", "FTPSampler.upload", "false", ("Download", "false"), ("Upload", "true"))
            with { Tag = "boolProp" },
        Flag("Binary mode", "FTPSampler.binarymode"),
        Flag("Save response data", "FTPSampler.saveresponse")
    ];

    private static readonly Field[] JmsConnectionFields =
    [
        Choice("Use jndi.properties", "jms.jndi_properties", "false", ("No", "false"), ("Yes", "true")),
        new("Initial context factory", "jms.initial_context_factory"),
        new("Provider URL", "jms.provider_url"),
        new("Connection factory", "jms.connection_factory"),
        new("Destination", "jms.topic"),
        Flag("Set destination at startup", "jms.destination_static", true),
        Flag("Use authentication", "jms.authenticate"),
        new("Username", "jms.security_principle"),
        new("Password", "jms.security_credentials", Password: true),
        new("Samples to aggregate", "jms.iterations", "1", NewValue: "1"),
        new("Reconnect on error codes", "jms_error_reconnect_on_codes")
    ];

    private static Field[]? ProtocolFields(string type) => type switch
    {
        "TCPSampler" => [.. TcpFields, .. LoginFields],
        "TCPConfigGui" => TcpFields,
        "FTPSampler" => [.. FtpFields, .. LoginFields],
        "FtpConfigGui" => FtpFields,
        "JavaSampler" =>
        [
            new("Java sampler class", "classname", "org.apache.jmeter.protocol.java.test.JavaTest",
                NewValue: "org.apache.jmeter.protocol.java.test.JavaTest")
        ],
        "JUnitSampler" =>
        [
            Flag("Search JUnit 4 annotations", "junitsampler.junit4"),
            new("Package filter", "junitsampler.pkg.filter"),
            new("JUnit test class", "junitSampler.classname"),
            new("Test method", "junitsampler.method"),
            new("Constructor argument", "junitsampler.constructorstring"),
            Flag("Skip setUp and tearDown", "junitsampler.exec.setup"),
            Flag("Create an instance per sample", "junitsampler.createinstancepersample"),
            Flag("Append assertion failures", "junitsampler.append.error"),
            Flag("Append runtime exceptions", "junitsampler.append.exception"),
            new("Success code", "junitsampler.success.code", "1000", NewValue: "1000"),
            new("Success message", "junitsampler.success", "Test successful", NewValue: "Test successful"),
            new("Failure code", "junitsampler.failure.code", "0001", NewValue: "0001"),
            new("Failure message", "junitsampler.failure", "Test failed", NewValue: "Test failed"),
            new("Error code", "junitsampler.error.code", "9999", NewValue: "9999"),
            new("Error message", "junitsampler.error", "An unexpected error occurred",
                NewValue: "An unexpected error occurred")
        ],
        "BackendListener" =>
        [
            new("Backend listener class", "classname"),
            new("Asynchronous queue size", "QUEUE_SIZE", "5000")
        ],
        "JMSSampler" =>
        [
            new("Queue connection factory", "JMSSampler.queueconnectionfactory"),
            new("Send queue", "JMSSampler.SendQueue"),
            new("Receive queue", "JMSSampler.ReceiveQueue"),
            Flag("Use non-persistent delivery", "JMSSampler.isNonPersistent"),
            Flag("Use request message ID for correlation", "JMSSampler.useReqMsgIdAsCorrelId"),
            Flag("Use response message ID for correlation", "JMSSampler.useResMsgIdAsCorrelId"),
            new("Timeout (ms)", "JMSSampler.timeout"),
            new("Expiration (ms)", "JMSSampler.expiration", "0"),
            new("Priority", "JMSSampler.priority", "4"),
            new("Message selector", "JMSSampler.jmsSelector"),
            new("Samples to aggregate", "JMSSampler.jmsNumberOfSamplesToAggregate", "1"),
            new("Message content", "HTTPSamper.xml_data", Multiline: true),
            new("Initial context factory", "JMSSampler.initialContextFactory"),
            new("Provider URL", "JMSSampler.contextProviderUrl")
        ],
        "PublisherSampler" =>
        [
            .. JmsConnectionFields,
            Choice("Message type", "jms.config_msg_type", "jms_text_message",
                ("Text", "jms_text_message"), ("Map", "jms_map_message"),
                ("Object", "jms_object_message"), ("Bytes", "jms_bytes_message"))
                with { NewValue = "jms_text_message" },
            Choice("Message source", "jms.config_choice", "jms_use_text",
                ("Inline text", "jms_use_text"), ("File", "jms_use_file"),
                ("Random file from directory", "jms_use_random_file")) with { NewValue = "jms_use_text" },
            new("Message file", "jms.input_file", File: true),
            new("Message file directory", "jms.random_path"),
            new("File encoding", "jms.file_encoding", "<RAW>"),
            new("Message contents", "jms.text_message", Multiline: true),
            new("Expiration (ms)", "jms.expiration", "0"),
            new("Priority", "jms.priority", "4"),
            Flag("Use non-persistent delivery", "jms.non_persistent")
        ],
        "SubscriberSampler" =>
        [
            .. JmsConnectionFields,
            new("Durable subscription ID", "jms.durableSubscriptionId"),
            new("Client ID", "jms.clientId"),
            new("Message selector", "jms.selector"),
            Choice("Client mode", "jms.client_choice", "jms_subscriber_receive",
                ("MessageConsumer.receive()", "jms_subscriber_receive"),
                ("MessageListener.onMessage()", "jms_subscriber_on_message"))
                with { NewValue = "jms_subscriber_receive" },
            Choice("Store response", "jms.read_response", "true", ("Yes", "true"), ("No", "false"))
                with { NewValue = "true" },
            Flag("Stop between samples", "jms.stop_between_samples"),
            new("Timeout (ms)", "jms.timeout"),
            new("Pause between errors (ms)", "jms_error_pause_between"),
            new("Separator", "jms.separator")
        ],
        _ => null
    };

    private void AddTcpInheritableFlag(XElement element, string label, string property)
    {
        shown.Add(property);
        AddChoice(label, Read(element, property) ?? "",
            [("Inherit", ""), ("Enable", "true"), ("Disable", "false")], value =>
            {
                if (value.Length == 0)
                {
                    Find(element, property)?.Remove();
                }
                else
                {
                    Write(element, property, "boolProp", value);
                }
            });
    }

    private void AddJmsCommunicationStyle(XElement element)
    {
        const string property = "JMSSampler.communicationStyle";
        const string legacy = "JMSSampler.isFireAndForget";
        shown.Add(property);
        shown.Add(legacy);
        string value = bool.TryParse(Read(element, legacy), out bool oneWay)
            ? oneWay ? "0" : "1"
            : Read(element, property) ?? "0";
        AddChoice("Communication style", value,
            [("Request only", "0"), ("Request and reply", "1"), ("Read", "2"), ("Browse", "3"), ("Clear", "4")],
            selection =>
            {
                Write(element, property, "intProp", selection);
                Find(element, legacy)?.Remove();
            });
    }

    private static XElement GetArguments(XElement element, string key) =>
        GetCollection(GetElement(element, key, "Arguments"), "Arguments.arguments");

    private static void InitializeJavaParameters(XElement element)
    {
        XElement arguments = GetArguments(element, "arguments");
        (string Name, string Value)[] defaults =
        [
            ("Sleep_Time", "100"), ("Sleep_Mask", "0xFF"), ("Label", ""), ("ResponseCode", ""),
            ("ResponseMessage", ""), ("Status", "OK"), ("SamplerData", ""), ("ResultData", "")
        ];
        foreach (var (name, value) in defaults)
        {
            arguments.Add(new XElement("elementProp", new XAttribute("name", name), new XAttribute("elementType", "Argument"),
                JmxPlan.Property("stringProp", "Argument.name", name),
                JmxPlan.Property("stringProp", "Argument.value", value),
                JmxPlan.Property("stringProp", "Argument.metadata", "=")));
        }
    }

    private void AddArguments(XElement element, string key, string label)
    {
        shown.Add(key);
        addField(label, CollectionGrid(label,
            () => Find(element, key) is XElement arguments ? Find(arguments, "Arguments.arguments") : null,
            () => GetArguments(element, key), "Argument",
            [new("Name", "Argument.name"), new("Value", "Argument.value")], nameKey: "Argument.name",
            initialize: entry => Write(entry, "Argument.metadata", "stringProp", "=")));
    }

    private static XElement GetJmsProperties(XElement element, string key) =>
        GetCollection(GetElement(element, key, "JMSProperties"), "JMSProperties.properties");

    private void AddJmsProperties(XElement element, string key)
    {
        const string label = "JMS message properties";
        if (((string?)Find(element, key)?.Attribute("elementType"))?.Split('.').Last() == "Arguments")
        {
            AddArguments(element, key, label);
            return;
        }
        shown.Add(key);
        addField(label, CollectionGrid(label,
            () => Find(element, key) is XElement properties ? Find(properties, "JMSProperties.properties") : null,
            () => GetJmsProperties(element, key), "JMSProperty",
            [new("Name", "JMSProperty.name"), new("Value", "JMSProperty.value"),
                new("Java type", "JMSProperty.type", "java.lang.String")], nameKey: "JMSProperty.name"));
    }
}
