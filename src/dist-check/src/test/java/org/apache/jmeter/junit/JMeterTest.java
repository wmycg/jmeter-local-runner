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

package org.apache.jmeter.junit;

import static org.junit.jupiter.api.Assertions.assertEquals;
import static org.junit.jupiter.api.Assertions.fail;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.IOException;
import java.io.ObjectInputStream;
import java.io.ObjectOutputStream;
import java.io.Serializable;
import java.lang.reflect.InvocationTargetException;
import java.lang.reflect.Modifier;
import java.util.ArrayList;
import java.util.Collection;
import java.util.List;
import java.util.Map;
import java.util.stream.Collectors;
import java.util.stream.Stream;

import org.apache.jmeter.util.JMeterUtils;
import org.apache.jorphan.util.JOrphanUtils;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.MethodSource;

public class JMeterTest extends JMeterTestCase {
    private static volatile boolean classPathShown;

    public static <T> List<T> keysWithFalseValues(Map<? extends T, Boolean> map) {
        return map.entrySet().stream()
                .filter(e -> !e.getValue().equals(true))
                .map(Map.Entry::getKey)
                .sorted()
                .collect(Collectors.toList());
    }

    static Stream<Serializable> serializableObjects() throws IOException {
        return getObjects(Serializable.class)
                .stream()
                .map(Serializable.class::cast)
                .filter(o -> !o.getClass().getName().endsWith("_Stub"));
    }

    @ParameterizedTest
    @MethodSource("serializableObjects")
    public void runSerialTest(Serializable serObj) {
        try {
            ByteArrayOutputStream bytes = new ByteArrayOutputStream();
            try (ObjectOutputStream out = new ObjectOutputStream(bytes)) {
                out.writeObject(serObj);
            }
            try (ObjectInputStream in = new ObjectInputStream(new ByteArrayInputStream(bytes.toByteArray()))) {
                Object readObject = in.readObject();
                assertEquals(serObj.getClass(), readObject.getClass(),
                        () -> "deserializing class: " + serObj.getClass().getName());
            }
        } catch (Exception e) {
            fail("serialization of " + serObj.getClass().getName() + " failed", e);
        }
    }

    @SuppressWarnings("deprecation")
    public static Collection<Object> getObjects(Class<?> extendsClass) throws IOException {
        List<Object> objects = new ArrayList<>();
        for (String className : JMeterUtils.findClassesThatExtend(extendsClass)) {
            if (className.endsWith("RemoteJMeterEngineImpl") || className.endsWith("RemoteSampleListenerImpl")) {
                continue; // Instantiation starts a remote server or listener.
            }
            if (className.startsWith("org.apache.jmeter.testelement.schema.")
                    && className.endsWith("PropertyDescriptor")) {
                continue; // Property descriptors require constructor arguments.
            }
            try {
                Class<?> type = Class.forName(className);
                if (!type.isEnum() && !Modifier.isAbstract(type.getModifiers()) && !type.isInterface()) {
                    objects.add(type.getDeclaredConstructor().newInstance());
                }
            } catch (ReflectiveOperationException | RuntimeException | LinkageError e) {
                Throwable cause = e instanceof InvocationTargetException ? e.getCause() : e;
                String message = "Unable to instantiate " + className + " for service " + extendsClass;
                if (extendsClass.equals(Serializable.class)) {
                    System.err.println(message + ", " + cause);
                } else {
                    throw new IllegalStateException(message, cause);
                }
            }
        }

        if (objects.isEmpty()) {
            System.out.println("No classes found that extend " + extendsClass.getName() + ". Check the following:");
            System.out.println("Search paths are:");
            for (String path : JMeterUtils.getSearchPaths()) {
                System.out.println(path);
            }
            if (!classPathShown) {
                System.out.println("Class path is:");
                for (String path : JOrphanUtils.split(System.getProperty("java.class.path"), File.pathSeparator)) {
                    System.out.println(path);
                }
                classPathShown = true;
            }
        }
        return objects;
    }
}
