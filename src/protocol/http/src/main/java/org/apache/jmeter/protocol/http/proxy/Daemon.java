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

import java.io.IOException;
import java.io.InterruptedIOException;
import java.net.InetAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.SocketException;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.TimeUnit;

import org.apache.jorphan.util.JOrphanUtils;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * Web daemon thread. Creates main socket on port configured port (8888 by default) and listens on it
 * forever. For each client request, creates a Proxy thread to handle the request.
 */
public class Daemon extends Thread {

    private static final Logger log = LoggerFactory.getLogger(Daemon.class);

    /**
     * The time (in milliseconds) to wait when accepting a client connection.
     * The accept will be retried until the Daemon is told to stop. So this
     * interval is the longest time that the Daemon will have to wait after
     * being told to stop.
     */
    private static final int ACCEPT_TIMEOUT = 1000;

    /** The port to listen on. */
    private final int daemonPort;

    private final ServerSocket mainSocket;

    /** True if the Daemon is currently running. */
    private volatile boolean running = true;

    private final boolean localRecording;

    // Populated only by the accept thread. The caller reads it after joining that thread.
    private final List<Proxy> recordingWorkers = new ArrayList<>();

    /** The target which will receive the generated JMeter test components. */
    private final ProxyControl target;

    /**
     * The proxy class which will be used to handle individual requests. This
     * class must be the {@link Proxy} class or a subclass.
     */
    private final Class<? extends Proxy> proxyClass;

    /**
     * Create a new Daemon with the specified port and target.
     *
     * @param port
     *            the port to listen on.
     * @param target
     *            the target which will receive the generated JMeter test
     *            components.
     * @throws IOException if an I/O error occurs opening the socket
     * @throws IllegalArgumentException if <code>port</code> is outside the allowed range from <code>0</code> to <code>65535</code>
     * @throws SocketException when something is wrong on the underlying protocol layer
     */
    public Daemon(int port, ProxyControl target) throws IOException {
        this(port, target, Proxy.class);
    }

    /**
     * Create a new Daemon with the specified port and target, using the
     * specified class to handle individual requests.
     *
     * @param port
     *            the port to listen on.
     * @param target
     *            the target which will receive the generated JMeter test
     *            components.
     * @param proxyClass
     *            the proxy class to use to handle individual requests. This
     *            class must be the {@link Proxy} class or a subclass.
     * @throws IOException if an I/O error occurs opening the socket
     * @throws IllegalArgumentException if <code>port</code> is outside the allowed range from <code>0</code> to <code>65535</code>
     * @throws SocketException when something is wrong on the underlying protocol layer
     */
    public Daemon(int port, ProxyControl target, Class<? extends Proxy> proxyClass) throws IOException {
        this(port, target, proxyClass, null);
    }

    Daemon(int port, ProxyControl target, InetAddress bindAddress) throws IOException {
        this(port, target, Proxy.class, bindAddress);
    }

    private Daemon(int port, ProxyControl target, Class<? extends Proxy> proxyClass, InetAddress bindAddress)
            throws IOException {
        super("HTTP Proxy Daemon");
        this.target = target;
        this.daemonPort = port;
        this.proxyClass = proxyClass;
        this.localRecording = bindAddress != null;
        log.info("Creating Daemon Socket on port: {}", daemonPort);
        mainSocket = new ServerSocket(daemonPort, 0, bindAddress);
        mainSocket.setSoTimeout(ACCEPT_TIMEOUT);
    }

    int getLocalPort() {
        return mainSocket.getLocalPort();
    }

    /**
     * Listen on the daemon port and handle incoming requests. This method will
     * not exit until {@link #stopServer()} is called or an error occurs.
     */
    @Override
    public void run() {
        log.info("Test Script Recorder up and running!");

        // Maps to contain page and form encodings
        Map<String, String> pageEncodings = Collections.synchronizedMap(new HashMap<>());
        Map<String, String> formEncodings = Collections.synchronizedMap(new HashMap<>());
        pageEncodings.put(AbstractSamplerCreator.DEFAULT_ENCODING_KEY, target.getDefaultEncoding());

        try {
            while (running) {
                try {
                    // Listen on main socket
                    Socket clientSocket = mainSocket.accept();
                    if (running) {
                        // Pass request to new proxy thread
                        Proxy thd = proxyClass.getDeclaredConstructor().newInstance();
                        thd.configure(clientSocket, target, pageEncodings, formEncodings);
                        if (localRecording) {
                            recordingWorkers.removeIf(worker -> !worker.isAlive());
                            thd.setDaemon(true);
                            recordingWorkers.add(thd);
                        }
                        thd.start();
                    } else {
                        clientSocket.close();
                    }
                } catch (InterruptedIOException ignored) {
                    // Timeout occurred. Ignore, and keep looping until we're
                    // told to stop running.
                }
            }
            log.info("HTTP(S) Test Script Recorder stopped");
        } catch (Exception e) {
            if (running) {
                log.warn("HTTP(S) Test Script Recorder stopped", e);
            }
        } finally {
            JOrphanUtils.closeQuietly(mainSocket);
        }
    }

    /**
     * Stop the proxy daemon. The daemon may not stop immediately.
     *
     * see #ACCEPT_TIMEOUT
     */
    public void stopServer() {
        running = false;
    }

    void closeRecordingSocket() {
        stopServer();
        JOrphanUtils.closeQuietly(mainSocket);
    }

    void finishRecording() throws IOException, InterruptedException {
        closeRecordingSocket();
        join();
        for (Proxy worker : recordingWorkers) {
            worker.cancelPendingClient();
        }
        long deadline = System.nanoTime() + TimeUnit.SECONDS.toNanos(10);
        for (Proxy worker : recordingWorkers) {
            long remaining = deadline - System.nanoTime();
            if (remaining > 0 && worker.isAlive()) {
                worker.join(Math.max(1, TimeUnit.NANOSECONDS.toMillis(remaining)));
            }
            if (worker.isAlive()) {
                throw new IOException("Timed out waiting for HTTP recorder requests to finish");
            }
        }
    }
}
