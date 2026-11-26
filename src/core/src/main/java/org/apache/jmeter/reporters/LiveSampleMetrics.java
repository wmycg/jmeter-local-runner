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

import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.ScheduledFuture;
import java.util.concurrent.TimeUnit;

import org.apache.jmeter.samplers.SampleResult;

/**
 * Optional interval totals streamed by the CLI to the desktop runner.
 */
public final class LiveSampleMetrics implements AutoCloseable {
    private static final int STRIPE_COUNT = 32;
    private static final long INTERVAL_SECONDS = 2;
    private final Counts[] stripes = new Counts[STRIPE_COUNT];
    private ScheduledExecutorService publisher;
    private ScheduledFuture<?> publication;
    private long startedAt;
    private long lastElapsed;
    private boolean finished;

    public LiveSampleMetrics() {
        for (int index = 0; index < stripes.length; index++) {
            stripes[index] = new Counts();
        }
    }

    void record(SampleResult result) {
        // Sample threads update different counters. Snapshotting never holds more than one stripe lock.
        int index = (int) Thread.currentThread().getId() & (STRIPE_COUNT - 1);
        Counts stripe = stripes[index];
        synchronized (stripe) {
            stripe.samples += result.getSampleCount();
            stripe.errors += result.getErrorCount();
            stripe.sampleTime += result.getTime();
        }
    }

    public synchronized void start() {
        if (publisher != null || finished) {
            return;
        }
        startedAt = System.nanoTime();
        publisher = Executors.newSingleThreadScheduledExecutor(task -> {
            Thread thread = new Thread(task, "JMeter live metrics");
            thread.setDaemon(true);
            return thread;
        });
        publication = publisher.scheduleWithFixedDelay(this::publishInterval,
                INTERVAL_SECONDS, INTERVAL_SECONDS, TimeUnit.SECONDS);
    }

    private synchronized void publishInterval() {
        if (!finished) {
            publish(false);
        }
    }

    @Override
    public synchronized void close() {
        if (finished) {
            return;
        }
        finished = true;
        if (publisher != null) {
            publication.cancel(false);
            publisher.shutdown();
            publish(true);
        }
    }

    private void publish(boolean last) {
        long elapsed = Math.max(lastElapsed + 1, TimeUnit.NANOSECONDS.toMillis(System.nanoTime() - startedAt));
        long samples = 0;
        long errors = 0;
        long sampleTime = 0;
        for (Counts stripe : stripes) {
            synchronized (stripe) {
                samples += stripe.samples;
                errors += stripe.errors;
                sampleTime += stripe.sampleTime;
                stripe.samples = 0;
                stripe.errors = 0;
                stripe.sampleTime = 0;
            }
        }
        if (!last || samples != 0 || lastElapsed == 0) {
            // elapsed ms, interval ms, sample count, error count, summed sample duration in ms
            System.out.println("JMETER_LIVE_V1 " + elapsed + "," + (elapsed - lastElapsed) + "," // NOSONAR
                    + samples + "," + errors + "," + sampleTime);
            lastElapsed = elapsed;
        }
    }

    private static final class Counts {
        long samples;
        long errors;
        long sampleTime;
    }
}
