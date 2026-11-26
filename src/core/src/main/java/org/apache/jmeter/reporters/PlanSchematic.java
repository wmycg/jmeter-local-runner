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

package org.apache.jmeter.reporters;

import java.io.BufferedOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.util.Objects;

import javax.xml.XMLConstants;
import javax.xml.parsers.ParserConfigurationException;
import javax.xml.parsers.SAXParserFactory;
import javax.xml.transform.Source;
import javax.xml.transform.Transformer;
import javax.xml.transform.TransformerException;
import javax.xml.transform.TransformerFactory;
import javax.xml.transform.sax.SAXSource;
import javax.xml.transform.stream.StreamResult;
import javax.xml.transform.stream.StreamSource;

import org.apache.jmeter.util.JMeterUtils;
import org.xml.sax.InputSource;
import org.xml.sax.SAXException;
import org.xml.sax.XMLReader;

/**
 * Exports a JMX plan as an HTML schematic using the configured stylesheet.
 */
public final class PlanSchematic {
    private PlanSchematic() {
    }

    public static void generate(Path plan, Path output) throws IOException, TransformerException {
        Path destination = output.toAbsolutePath().normalize();
        if (Files.exists(destination) && Files.isSameFile(plan, destination)) {
            throw new IOException("Choose a different file for the schematic output");
        }

        TransformerFactory factory = TransformerFactory.newInstance(
                "net.sf.saxon.BasicTransformerFactory", Thread.currentThread().getContextClassLoader());
        factory.setFeature(XMLConstants.FEATURE_SECURE_PROCESSING, true);
        String customStylesheet = JMeterUtils.getPropDefault("docgeneration.schematic_xsl", "");
        Source stylesheet = customStylesheet.isEmpty()
                ? new StreamSource(Objects.requireNonNull(PlanSchematic.class
                        .getResource("/org/apache/jmeter/gui/action/schematic.xsl")).toExternalForm())
                : new StreamSource(Path.of(customStylesheet).toFile());
        Transformer transformer = factory.newTransformer(stylesheet);
        Path temporary = Files.createTempFile(destination.getParent(), ".schematic-", ".html");
        try {
            try (OutputStream stream = new BufferedOutputStream(Files.newOutputStream(temporary))) {
                StreamResult result = new StreamResult(stream);
                result.setSystemId(destination.toUri().toString());
                transformer.transform(planSource(plan), result);
            }
            Files.move(temporary, destination, StandardCopyOption.REPLACE_EXISTING);
        } finally {
            Files.deleteIfExists(temporary);
        }
    }

    private static SAXSource planSource(Path plan) throws TransformerException {
        SAXParserFactory factory = SAXParserFactory.newDefaultInstance();
        factory.setNamespaceAware(true);
        try {
            factory.setFeature(XMLConstants.FEATURE_SECURE_PROCESSING, true);
            factory.setFeature("http://apache.org/xml/features/disallow-doctype-decl", true);
            XMLReader reader = factory.newSAXParser().getXMLReader();
            return new SAXSource(reader, new InputSource(plan.toUri().toString()));
        } catch (ParserConfigurationException | SAXException e) {
            throw new TransformerException("Could not configure the schematic XML parser", e);
        }
    }
}
