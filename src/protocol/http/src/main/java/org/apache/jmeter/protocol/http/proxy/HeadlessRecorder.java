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

package org.apache.jmeter.protocol.http.proxy;

import java.io.BufferedReader;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.net.InetAddress;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.List;
import java.util.Properties;

import org.apache.jmeter.save.SaveService;
import org.apache.jmeter.util.JMeterUtils;
import org.apache.jorphan.collections.HashTree;
import org.apache.jorphan.collections.SearchByClass;

/** Standalone process for recording localhost HTTP(S) proxy traffic to a JMX fragment. */
public final class HeadlessRecorder {
    private HeadlessRecorder() {
    }

    public static void main(String[] args) {
        try {
            run(args);
        } catch (Exception e) {
            e.printStackTrace(System.err);
            System.exit(1);
        }
    }

    private static void run(String[] args) throws IOException, InterruptedException {
        if (args.length < 3 || args.length > 4) {
            throw new IllegalArgumentException(
                    "Usage: HeadlessRecorder <jmeter-home> <port> <output.jmx> [recorder-settings.jmx]");
        }
        Path home = Path.of(args[0]).toAbsolutePath();
        int port = Integer.parseInt(args[1]);
        Path output = Path.of(args[2]);
        initJMeter(home);

        ProxyControl recorder;
        RecordedSamples samples;
        if (args.length == 4) {
            HashTree tree = SaveService.loadTree(new File(args[3]));
            SearchByClass<ProxyControl> search = new SearchByClass<>(ProxyControl.class);
            tree.traverse(search);
            if (search.getSearchResults().size() != 1) {
                throw new IOException("Recorder settings must contain exactly one HTTP(S) Test Script Recorder");
            }
            recorder = search.getSearchResults().iterator().next();
            samples = new RecordedSamples(recorder, search.getSubTree(recorder).getTree(recorder).list());
        } else {
            recorder = new ProxyControl();
            samples = new RecordedSamples(recorder, List.of());
        }

        int localPort = recorder.startRecording(port, InetAddress.getByAddress(new byte[]{127, 0, 0, 1}), samples);
        System.out.println("JMETER_RECORDER_READY " + localPort);
        System.out.flush();
        boolean saveRecording;
        try (BufferedReader control = new BufferedReader(new InputStreamReader(System.in, StandardCharsets.UTF_8))) {
            String command = control.readLine();
            saveRecording = "STOP".equals(command);
            if (command != null && !saveRecording) {
                throw new IOException("Unknown HTTP(S) recorder command");
            }
        } finally {
            recorder.finishRecording();
        }
        if (saveRecording) {
            try (OutputStream stream = Files.newOutputStream(output)) {
                SaveService.saveTree(samples.getTree(), stream);
            }
        }
    }

    private static void initJMeter(Path home) throws IOException {
        JMeterUtils.setJMeterHome(home.toString());
        JMeterUtils.loadJMeterProperties(home.resolve("bin").resolve("jmeter.properties").toString());
        loadProperties("user.properties", JMeterUtils.getJMeterProperties());
        loadProperties("system.properties", System.getProperties());
        JMeterUtils.initLocale();
    }

    private static void loadProperties(String property, Properties destination) throws IOException {
        String fileName = JMeterUtils.getPropDefault(property, "");
        if (!fileName.isEmpty()) {
            File file = JMeterUtils.findFile(fileName);
            if (file.canRead()) {
                try (InputStream stream = Files.newInputStream(file.toPath())) {
                    destination.load(stream);
                }
            }
        }
    }
}
