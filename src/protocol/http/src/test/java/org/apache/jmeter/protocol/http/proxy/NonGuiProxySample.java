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

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.net.InetAddress;
import java.util.List;

import org.apache.http.HttpHost;
import org.apache.http.client.methods.CloseableHttpResponse;
import org.apache.http.client.methods.HttpGet;
import org.apache.http.impl.client.CloseableHttpClient;
import org.apache.http.impl.client.HttpClients;
import org.apache.http.impl.conn.DefaultProxyRoutePlanner;
import org.apache.jmeter.save.SaveService;
import org.apache.jmeter.util.JMeterUtils;

public class NonGuiProxySample {
    public static void main(String[] args) throws IOException, InterruptedException {
        JMeterUtils.setJMeterHome("./"); // Or wherever you put it.
        JMeterUtils.loadJMeterProperties(JMeterUtils.getJMeterBinDir()
                + "/jmeter.properties");
        JMeterUtils.initLocale();

        ProxyControl proxy = new ProxyControl();
        RecordedSamples samples = new RecordedSamples(proxy, List.of());
        InetAddress address = InetAddress.getByAddress(new byte[]{127, 0, 0, 1});
        int port = proxy.startRecording(0, address, samples);
        HttpHost proxyHost = new HttpHost(address, port);
        DefaultProxyRoutePlanner routePlanner = new DefaultProxyRoutePlanner(proxyHost);
        try (CloseableHttpClient client = HttpClients.custom().setRoutePlanner(routePlanner).build();
                CloseableHttpResponse response = client.execute(new HttpGet("http://example.invalid"))) {
            System.out.println(response.getStatusLine());
        } finally {
            proxy.finishRecording();
        }

        try (ByteArrayOutputStream out = new ByteArrayOutputStream()) {
            SaveService.saveTree(samples.getTree(), out);
            System.out.println(out);
        }

    }
}
