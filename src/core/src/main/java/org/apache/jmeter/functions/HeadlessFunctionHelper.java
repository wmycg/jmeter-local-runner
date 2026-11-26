/*
 * Licensed to the Apache Software Foundation (ASF) under one or more
 * contributor license agreements.  See the NOTICE file distributed with
 * this work for additional information regarding copyright ownership.
 * The ASF licenses this file to you under the Apache License, Version 2.0
 * (the "License"); you may not use this file except in compliance with
 * the License.  You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

package org.apache.jmeter.functions;

import java.io.BufferedReader;
import java.io.BufferedWriter;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.io.PrintStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;

import org.apache.jmeter.engine.util.CompoundVariable;
import org.apache.jmeter.threads.JMeterContext;
import org.apache.jmeter.threads.JMeterContextService;
import org.apache.jmeter.threads.JMeterThread;
import org.apache.jmeter.threads.JMeterVariables;
import org.apache.jmeter.threads.ThreadGroup;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import com.fasterxml.jackson.databind.json.JsonMapper;

/**
 * Runs a function preview session for a desktop client over standard input and output.
 */
public final class HeadlessFunctionHelper {
    private static final Logger LOG = LoggerFactory.getLogger(HeadlessFunctionHelper.class);
    private static final String PREFIX = "JMETER_FUNCTION_V1 ";
    private static final JsonMapper JSON = JsonMapper.builder().build();

    private HeadlessFunctionHelper() {
    }

    public static void run() throws IOException {
        PrintStream output = System.out;
        // Functions can print to stdout. Keep their output out of the protocol stream.
        System.setOut(System.err);
        try (BufferedReader input = new BufferedReader(new InputStreamReader(System.in, StandardCharsets.UTF_8))) {
            BufferedWriter writer = new BufferedWriter(new OutputStreamWriter(output, StandardCharsets.UTF_8));
            write(writer, catalog());
            JMeterVariables variables = new JMeterVariables();
            String line;
            while ((line = input.readLine()) != null) {
                Request request = JSON.readValue(line, Request.class);
                switch (request.command()) {
                    case "reset" -> {
                        variables = new JMeterVariables();
                        write(writer, new Preview("", variableValues(variables), null));
                    }
                    case "evaluate" -> write(writer, evaluate(request.expression(), variables));
                    default -> throw new IOException("Unknown Function Helper command: " + request.command());
                }
            }
        } finally {
            JMeterContextService.getContext().clear();
            System.setOut(output);
        }
    }

    private static List<Entry> catalog() {
        String[] names = CompoundVariable.getFunctionNames();
        Arrays.sort(names, String.CASE_INSENSITIVE_ORDER);
        List<Entry> entries = new ArrayList<>(names.length);
        for (String name : names) {
            try {
                Function function = CompoundVariable.getFunctionClass(name).getDeclaredConstructor().newInstance();
                entries.add(new Entry(name, function.getArgumentDesc()));
            } catch (ReflectiveOperationException | RuntimeException err) {
                LOG.warn("Unable to read the arguments for {}", name, err);
                entries.add(new Entry(name, List.of()));
            }
        }
        return entries;
    }

    private static Preview evaluate(String expression, JMeterVariables variables) {
        JMeterContext context = JMeterContextService.getContext();
        context.setVariables(variables);
        context.setThreadNum(1);
        variables.put(JMeterThread.LAST_SAMPLE_OK, "true");
        ThreadGroup group = new ThreadGroup();
        group.setName("FunctionHelper-Dialog-ThreadGroup");
        context.setThreadGroup(group);
        try {
            CompoundVariable function = new CompoundVariable();
            function.setParameters(expression);
            return new Preview(function.execute().trim(), variableValues(variables), null);
        } catch (InvalidVariableException | RuntimeException err) {
            LOG.warn("Function preview failed", err);
            return new Preview("", variableValues(variables), err.toString());
        }
    }

    private static Map<String, String> variableValues(JMeterVariables variables) {
        Map<String, String> values = new TreeMap<>();
        variables.entrySet().forEach(entry -> values.put(entry.getKey(), String.valueOf(entry.getValue())));
        return values;
    }

    private static void write(BufferedWriter writer, Object message) throws IOException {
        writer.write(PREFIX);
        writer.write(JSON.writeValueAsString(message));
        writer.newLine();
        writer.flush();
    }

    private record Request(String command, String expression) {
    }

    private record Entry(String name, List<String> arguments) {
    }

    private record Preview(String result, Map<String, String> variables, String error) {
    }
}
