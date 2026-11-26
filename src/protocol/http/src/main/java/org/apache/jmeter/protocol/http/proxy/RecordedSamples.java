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

import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Collection;
import java.util.Deque;
import java.util.List;

import org.apache.jmeter.config.Arguments;
import org.apache.jmeter.config.ConfigTestElement;
import org.apache.jmeter.functions.InvalidVariableException;
import org.apache.jmeter.protocol.http.control.AuthManager;
import org.apache.jmeter.protocol.http.control.Authorization;
import org.apache.jmeter.protocol.http.sampler.HTTPSamplerBase;
import org.apache.jmeter.samplers.SampleEvent;
import org.apache.jmeter.samplers.SampleListener;
import org.apache.jmeter.testbeans.TestBeanHelper;
import org.apache.jmeter.testelement.TestElement;
import org.apache.jmeter.testelement.TestStateListener;
import org.apache.jmeter.timers.Timer;
import org.apache.jorphan.collections.HashTree;
import org.apache.jorphan.collections.ListedHashTree;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/** Collects the recorder's test elements in a JMX tree without a desktop tree model. */
final class RecordedSamples {
    private static final Logger log = LoggerFactory.getLogger(RecordedSamples.class);

    private final ProxyControl recorder;
    private final HashTree tree = new ListedHashTree();
    private final List<TestElement> timers = new ArrayList<>();
    private final List<ConfigTestElement> defaults = new ArrayList<>();
    private final Deque<Arguments> variables = new ArrayDeque<>();
    private final List<SampleListener> sampleListeners = new ArrayList<>();
    private final List<TestStateListener> testListeners = new ArrayList<>();

    private HashTree currentGroup = tree;
    private AuthManager authManager;
    private long lastSampleTime;

    RecordedSamples(ProxyControl recorder, Collection<Object> children) {
        this.recorder = recorder;
        for (Object child : children) {
            if (!(child instanceof TestElement element) || !element.isEnabled()) {
                continue;
            }
            if (element instanceof Timer) {
                timers.add(element);
            }
            if (element instanceof ConfigTestElement config) {
                defaults.add(config);
            }
            if (element instanceof Arguments args) {
                variables.addFirst(args);
            }
            if (element instanceof SampleListener listener) {
                sampleListeners.add(listener);
            }
            if (element instanceof TestStateListener listener) {
                testListeners.add(listener);
            }
        }
    }

    Collection<ConfigTestElement> getDefaults() {
        return defaults;
    }

    Collection<Arguments> getVariables() {
        return variables;
    }

    HashTree getTree() {
        return tree;
    }

    void start() {
        for (TestStateListener listener : testListeners) {
            if (listener instanceof TestElement element) {
                TestBeanHelper.prepare(element);
            }
            listener.testStarted();
        }
    }

    void end() {
        for (TestStateListener listener : testListeners) {
            listener.testEnded();
        }
    }

    void notifyListeners(SampleEvent event) {
        for (SampleListener listener : sampleListeners) {
            listener.sampleOccurred(event);
        }
    }

    void add(HTTPSamplerBase sampler, TestElement[] children, Authorization authorization,
            String prefix, int grouping, long sampleGap, boolean assertions) {
        long now = System.nanoTime();
        long elapsed = lastSampleTime == 0 ? 0 : java.util.concurrent.TimeUnit.NANOSECONDS.toMillis(now - lastSampleTime);
        boolean firstInBatch = lastSampleTime == 0 || elapsed > sampleGap;
        lastSampleTime = now;

        if (authorization != null) {
            if (authManager == null) {
                authManager = ProxyControl.newAuthorizationManager(authorization);
                tree.add(authManager);
            } else {
                authManager.addAuth(authorization);
            }
        }
        if (firstInBatch) {
            String name = prefix.isEmpty() ? sampler.getName() : prefix;
            switch (grouping) {
                case ProxyControl.GROUPING_ADD_SEPARATORS -> {
                    if (!tree.isEmpty()) {
                        tree.add(ProxyControl.newSimpleController("-------------------"));
                    }
                }
                case ProxyControl.GROUPING_IN_SIMPLE_CONTROLLERS ->
                        currentGroup = tree.add(ProxyControl.newSimpleController(name));
                case ProxyControl.GROUPING_IN_TRANSACTION_CONTROLLERS ->
                        currentGroup = tree.add(ProxyControl.newTransactionController(name));
                default -> { }
            }
        }
        if (grouping == ProxyControl.GROUPING_STORE_FIRST_ONLY) {
            if (!firstInBatch) {
                return;
            }
            sampler.setFollowRedirects(true);
            sampler.setImageParser(true);
        }

        HashTree sampleTree = currentGroup.add(sampler);
        if (firstInBatch) {
            if (assertions) {
                sampleTree.add(ProxyControl.newAssertion());
            }
            for (TestElement timer : timers) {
                try {
                    sampleTree.add(ProxyControl.newTimer(timer, elapsed));
                } catch (InvalidVariableException e) {
                    log.warn("Could not add recorder timer {}", timer.getName(), e);
                }
            }
        }
        for (TestElement element : children) {
            if (recorder.isAddableTestElement(element)) {
                sampleTree.add(element);
            }
        }
    }
}
