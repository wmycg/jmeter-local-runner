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

package org.apache.jmeter.protocol.http.curl;

import java.io.BufferedReader;
import java.io.File;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.net.MalformedURLException;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.time.LocalDateTime;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import org.apache.jmeter.config.Arguments;
import org.apache.jmeter.config.KeystoreConfig;
import org.apache.jmeter.protocol.http.control.AuthManager;
import org.apache.jmeter.protocol.http.control.Authorization;
import org.apache.jmeter.protocol.http.control.Cookie;
import org.apache.jmeter.protocol.http.control.CookieManager;
import org.apache.jmeter.protocol.http.control.DNSCacheManager;
import org.apache.jmeter.protocol.http.control.Header;
import org.apache.jmeter.protocol.http.control.HeaderManager;
import org.apache.jmeter.protocol.http.curl.BasicCurlParser.Request;
import org.apache.jmeter.protocol.http.sampler.HTTPSamplerFactory;
import org.apache.jmeter.protocol.http.sampler.HTTPSamplerProxy;
import org.apache.jmeter.protocol.http.util.HTTPFileArg;
import org.apache.jmeter.save.SaveService;
import org.apache.jmeter.testelement.TestElement;
import org.apache.jmeter.util.JMeterUtils;
import org.apache.jorphan.collections.HashTree;
import org.apache.jorphan.collections.ListedHashTree;
import org.apache.jorphan.util.StringUtilities;
import org.apache.tika.Tika;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/** Converts cURL text to a JMX fragment without executing its requests. */
public final class CurlImporter {
    private static final Logger LOGGER = LoggerFactory.getLogger(CurlImporter.class);
    private static final String ACCEPT_ENCODING = "Accept-Encoding";
    private static final String CERT = "cert";
    private static final Pattern COMMAND_START = Pattern.compile("(?im)^\\h*curl(?:\\.exe)?(?=\\s)");

    private final boolean importHeaderCookies;
    private final Tika tika = new Tika();

    public CurlImporter(boolean importHeaderCookies) {
        this.importHeaderCookies = importHeaderCookies;
    }

    public static void main(String[] args) {
        if (args.length != 3) {
            System.err.println("Usage: CurlImporter <jmeter-home> <output.jmx> <import-header-cookies>");
            System.exit(1);
            return;
        }
        try {
            Path home = Path.of(args[0]).toAbsolutePath();
            JMeterUtils.setJMeterHome(home.toString());
            JMeterUtils.loadJMeterProperties(home.resolve("bin").resolve("jmeter.properties").toString());
            JMeterUtils.initLocale();
            StringBuilder commands = new StringBuilder();
            try (BufferedReader input = new BufferedReader(new InputStreamReader(System.in, StandardCharsets.UTF_8))) {
                String line;
                while ((line = input.readLine()) != null) {
                    commands.append(line).append('\n');
                }
            }
            CurlImporter importer = new CurlImporter(Boolean.parseBoolean(args[2]));
            HashTree fragment = importer.importText(commands.toString());
            try (OutputStream output = Files.newOutputStream(Path.of(args[1]))) {
                SaveService.saveTree(fragment, output);
            }
        } catch (IllegalArgumentException | IOException e) {
            System.err.println(e.getMessage());
            System.exit(1);
        }
    }

    public HashTree importText(String text) {
        HashTree fragment = new ListedHashTree();
        List<String> commands = readCommands(text);
        List<Request> requests = parseCommands(commands);
        for (int i = 0; i < requests.size(); i++) {
            Request request = requests.get(i);
            try {
                HTTPSamplerProxy sampler = createHttpRequest(request, fragment, createCommentText(request));
                HashTree scope = fragment.getTree(sampler);
                sampler.removeProperty(sampler.getSchema().getHeaderManager());
                sampler.removeProperty(sampler.getSchema().getKeystoreConfig());

                if (!request.getAuthorization().getUser().isEmpty()) {
                    AuthManager auth = new AuthManager();
                    createAuthManager(request, auth);
                    scope.add(auth);
                }
                if (!request.getDnsServers().isEmpty() || request.getDnsResolver() != null) {
                    DNSCacheManager dns = new DNSCacheManager();
                    if (!request.getDnsServers().isEmpty()) {
                        createDnsServer(request, dns);
                    }
                    if (request.getDnsResolver() != null) {
                        createDnsResolver(request, dns);
                    }
                    scope.add(dns);
                }
                CookieManager cookies = new CookieManager();
                createCookieManager(cookies, request);
                if (!cookies.getCookies().isEmpty()) {
                    scope.add(cookies);
                }
            } catch (MalformedURLException | IllegalArgumentException e) {
                throw new IllegalArgumentException("Could not convert cURL command " + (i + 1), e);
            }
        }
        return fragment;
    }

    static List<String> readCommands(String text) {
        String normalized = text.replaceAll("[\\\\^]\\h*\\R", " ").strip();
        Matcher matcher = COMMAND_START.matcher(normalized);
        if (!matcher.find() || matcher.start() != 0) {
            throw new IllegalArgumentException("Enter one or more cURL commands");
        }
        List<String> commands = new ArrayList<>();
        int start = matcher.start();
        while (matcher.find()) {
            commands.add(normalized.substring(start, matcher.start()).strip());
            start = matcher.start();
        }
        commands.add(normalized.substring(start).strip());
        return commands;
    }

    static List<Request> parseCommands(List<String> commands) {
        BasicCurlParser parser = new BasicCurlParser();
        List<Request> requests = new ArrayList<>();
        for (int i = 0; i < commands.size(); i++) {
            try {
                Request request = parser.parse(commands.get(i).replaceFirst("(?i)^curl\\.exe(?=\\s)", "curl"));
                if (!StringUtilities.isNotEmpty(request.getUrl())) {
                    throw new IllegalArgumentException("Missing request URL");
                }
                requests.add(request);
            } catch (IllegalArgumentException | IndexOutOfBoundsException e) {
                throw new IllegalArgumentException("Invalid cURL command " + (i + 1), e);
            }
        }
        return requests;
    }

    private HTTPSamplerProxy createHttpRequest(Request request, HashTree parentHT, String commentText) throws MalformedURLException {
        HTTPSamplerProxy httpSampler = createSampler(request, commentText);
        HashTree samplerHT = parentHT.add(httpSampler);
        samplerHT.add(httpSampler.getHeaderManager());
        if (CERT.equals(request.getCaCert())) {
            samplerHT.add(httpSampler.getKeystoreConfig());
        }
        return httpSampler;
    }

    private HTTPSamplerProxy createSampler(Request request, String commentText) throws MalformedURLException {
        HTTPSamplerProxy httpSampler = (HTTPSamplerProxy) HTTPSamplerFactory
                .newInstance(HTTPSamplerFactory.DEFAULT_CLASSNAME);
        httpSampler.setProperty(TestElement.GUI_CLASS, "org.apache.jmeter.protocol.http.control.gui.HttpTestSampleGui");
        httpSampler.setProperty(TestElement.NAME, "HTTP Request");
        httpSampler.setComment(commentText.isEmpty() ? getDefaultComment() : commentText);
        URL url = new URL(request.getUrl());
        if (!"http".equals(url.getProtocol()) && !"https".equals(url.getProtocol())) {
            throw new IllegalArgumentException("Only HTTP and HTTPS URLs can be imported");
        }
        httpSampler.setProtocol(url.getProtocol());
        if (url.getPort() != -1) {
            httpSampler.setPort(url.getPort());
        }
        String path = url.getPath();
        String query = url.getQuery();
        if (StringUtilities.isNotEmpty(query)) {
            path += "?" + query;
        }
        // setMethod must be before setPath as setPath uses method to determine if parameters should be parsed or not
        httpSampler.setMethod(request.getMethod());
        httpSampler.setPath(path);
        httpSampler.setDomain(url.getHost());
        httpSampler.setUseKeepAlive(request.isKeepAlive());
        httpSampler.setFollowRedirects(true);
        HeaderManager headerManager = createHeaderManager(request);
        httpSampler.addTestElement(headerManager);
        configureTimeout(request, httpSampler);
        createProxyServer(request, httpSampler);
        if (request.getInterfaceName() != null) {
            httpSampler.setIpSourceType(1);
            httpSampler.setIpSource(request.getInterfaceName());
        }
        if (!"GET".equals(request.getMethod()) && request.getPostData() != null) {
            Arguments arguments = new Arguments();
            httpSampler.setArguments(arguments);
            httpSampler.setPostBodyRaw(true);
            httpSampler.addNonEncodedArgument("", request.getPostData(), "");
        }
        if (!request.getFormData().isEmpty() || !request.getFormStringData().isEmpty()) {
            setFormData(request, httpSampler);
            httpSampler.setDoMultipart(true);
        }
        if (CERT.equals(request.getCaCert())) {
            KeystoreConfig keystoreConfig = createKeystoreConfiguration();
            httpSampler.addTestElement(keystoreConfig);
        }
        return httpSampler;
    }

    private static void configureTimeout(Request request, HTTPSamplerProxy httpSampler) {
        double connectTimeout = request.getConnectTimeout();
        double maxTime = request.getMaxTime();
        if (connectTimeout >= 0) {
            httpSampler.setConnectTimeout(String.valueOf((int) request.getConnectTimeout()));
            if (maxTime >= 0) {
                maxTime = maxTime - connectTimeout;
            }
        }
        if (maxTime >= 0) {
            httpSampler.setResponseTimeout(String.valueOf((int) maxTime));
        }
    }

    /**
     *
     * @param request {@link Request}
     * @return {@link HeaderManager} element
     */
    private static HeaderManager createHeaderManager(Request request) {
        HeaderManager headerManager = new HeaderManager();
        headerManager.setProperty(TestElement.GUI_CLASS, "org.apache.jmeter.protocol.http.gui.HeaderPanel");
        headerManager.setProperty(TestElement.NAME, "HTTP HeaderManager");
        headerManager.setProperty(TestElement.COMMENTS, getDefaultComment());
        boolean hasAcceptEncoding = false;
        for (Map.Entry<String, String> header : request.getHeaders()) {
            String key = header.getKey();
            hasAcceptEncoding = hasAcceptEncoding || key.equalsIgnoreCase(ACCEPT_ENCODING);
            headerManager.getHeaders().addItem(new Header(key, header.getValue()));
        }
        if (!hasAcceptEncoding && request.isCompressed()) {
            headerManager.getHeaders().addItem(new Header(ACCEPT_ENCODING, "gzip, deflate"));
        }
        return headerManager;
    }

    /**
     * Configures a given Cookie Manager.
     *
     * @param cookieManager the manager to configure
     * @param request to copy information about cookies from
     */
    private void createCookieManager(CookieManager cookieManager, Request request) {
        cookieManager.setProperty(TestElement.GUI_CLASS, "org.apache.jmeter.protocol.http.gui.CookiePanel");
        cookieManager.setProperty(TestElement.NAME, "HTTP CookieManager");
        cookieManager.setProperty(TestElement.COMMENTS, getDefaultComment());
        for (Cookie cookie : request.getCookies(request.getUrl())) {
            cookieManager.getCookies().addItem(cookie);
        }
        if (importHeaderCookies) {
            for (Cookie c : request.getCookieInHeaders(request.getUrl())) {
                cookieManager.getCookies().addItem(c);
            }
        }
        if (!request.getFilepathCookie().isEmpty()) {
            String pathfileCookie = request.getFilepathCookie();
            File file = new File(pathfileCookie);
            if (file.isFile() && file.exists()) {
                try {
                    cookieManager.addFile(pathfileCookie);
                } catch (IOException e) {
                    LOGGER.error("Failed to read from File {}", pathfileCookie, e);
                    throw new IllegalArgumentException("Failed to read from File " + pathfileCookie);
                }
            } else {
                LOGGER.error("File {} doesn't exist", pathfileCookie);
                throw new IllegalArgumentException("File " + pathfileCookie + " doesn't exist");
            }
        }
    }

    private static KeystoreConfig createKeystoreConfiguration() {
        KeystoreConfig keystoreConfig = new KeystoreConfig();
        keystoreConfig.setProperty(TestElement.GUI_CLASS, "org.apache.jmeter.testbeans.gui.TestBeanGUI");
        keystoreConfig.setProperty(TestElement.NAME, "Keystore Configuration");
        keystoreConfig.setProperty(TestElement.COMMENTS, getDefaultComment());
        return keystoreConfig;
    }

    /**
     * Create Authorization manager
     *
     * @param request {@link Request}
     */
    private static void createAuthManager(Request request, AuthManager authManager) {
        Authorization auth = request.getAuthorization();
        authManager.setProperty(TestElement.GUI_CLASS, "org.apache.jmeter.protocol.http.gui.AuthPanel");
        authManager.setProperty(TestElement.NAME, "HTTP AuthorizationManager");
        authManager.setProperty(TestElement.COMMENTS, getDefaultComment());
        authManager.getAuthObjects().addItem(auth);
    }

    private static void createDnsServer(Request request, DNSCacheManager dnsCacheManager) {
        Set<String> dnsServers = request.getDnsServers();
        dnsCacheManager.setProperty(TestElement.GUI_CLASS, "org.apache.jmeter.protocol.http.gui.DNSCachePanel");
        dnsCacheManager.setProperty(TestElement.NAME, "DNS Cache Manager");
        dnsCacheManager.setProperty(TestElement.COMMENTS, getDefaultComment());
        dnsCacheManager.setCustomResolver(true);
        dnsCacheManager.getServers().clear();
        for (String dnsServer : dnsServers) {
            dnsCacheManager.addServer(dnsServer);
        }
    }
    private static void createDnsResolver(Request request, DNSCacheManager dnsCacheManager) {
        dnsCacheManager.setProperty(TestElement.GUI_CLASS, "org.apache.jmeter.protocol.http.gui.DNSCachePanel");
        dnsCacheManager.setProperty(TestElement.NAME, "DNS Cache Manager");
        dnsCacheManager.setCustomResolver(true);
        dnsCacheManager.getHosts().clear();
        String[] resolveParameters = request.getDnsResolver().split(":", 3);
        if (resolveParameters.length != 3) {
            throw new IllegalArgumentException("Expected a host, port and address for --resolve");
        }
        String port = resolveParameters[1];
        if (!"443".equals(port)
                && !"80".equals(port)
                && !"*".equals(port)) {
            dnsCacheManager.setProperty(TestElement.COMMENTS,
                    "Custom DNS resolver doesn't support port " + port);
        } else {
            dnsCacheManager.setProperty(TestElement.COMMENTS, getDefaultComment());
        }
        dnsCacheManager.addHost(resolveParameters[0], resolveParameters[2]);
    }

    @SuppressWarnings("JavaTimeDefaultTimeZone")
    private static String getDefaultComment() {
        return "Created from cURL on " + LocalDateTime.now().format(DateTimeFormatter.ISO_DATE_TIME);
    }
    private void setFormData(Request request, HTTPSamplerProxy httpSampler) {
        if (request.getPostData() != null) {
            throw new IllegalArgumentException("--form and --data can't appear in the same command");
        }
        List<HTTPFileArg> httpFileArgs = new ArrayList<>();
        for (Map.Entry<String, String> entry : request.getFormStringData()) {
            String formName = entry.getKey();
            String formValue = entry.getValue();
            httpSampler.addNonEncodedArgument(formName, formValue, "");
        }
        for (Map.Entry<String, ArgumentHolder> entry : request.getFormData()) {
            String formName = entry.getKey();
            ArgumentHolder formValueObject = entry.getValue();
            String formValue = formValueObject.getName();
            if (formValueObject instanceof FileArgumentHolder) {
                String contentType;
                if (formValueObject.hasContenType()) {
                    contentType = formValueObject.getContentType();
                } else {
                    try {
                        final File contentFile = new File(formValue);
                        if (contentFile.canRead()) {
                            contentType = tika.detect(contentFile);
                        } else {
                            LOGGER.info("Can not read file {}, so guessing contentType by extension.", formValue);
                            contentType = tika.detect(formValue);
                        }
                    } catch (IOException e) {
                        LOGGER.info(
                                "Could not detect contentType for file {} by content, so falling back to detection by filename",
                                formValue);
                        contentType = tika.detect(formValue);
                    }
                }
                httpFileArgs.add(new HTTPFileArg(formValue, formName, contentType));
            } else {
                if (formValueObject.hasContenType()) {
                    httpSampler.addNonEncodedArgument(formName, formValue, "", formValueObject.getContentType());
                } else {
                    httpSampler.addNonEncodedArgument(formName, formValue, "");
                }
            }
        }
        if (!httpFileArgs.isEmpty()) {
            httpSampler.setHTTPFiles(httpFileArgs.toArray(HTTPFileArg[]::new));
        }
    }

    private static void createProxyServer(Request request, HTTPSamplerProxy httpSampler) {
        Map<String, String> proxyServer = request.getProxyServer();
        for (Map.Entry<String, String> proxyPara : proxyServer.entrySet()) {
            String key = proxyPara.getKey();
            switch (key) {
                case "servername" -> httpSampler.setProxyHost(proxyPara.getValue());
                case "port" -> httpSampler.setProxyPortInt(proxyPara.getValue());
                case "scheme" -> httpSampler.setProxyScheme(proxyPara.getValue());
                case "username" -> httpSampler.setProxyUser(proxyPara.getValue());
                case "password" -> httpSampler.setProxyPass(proxyPara.getValue());
                default -> {
                }
            }
        }
    }

    public String createCommentText(Request request) {
        StringBuilder commentText = new StringBuilder();
        if (!request.getOptionsIgnored().isEmpty()) {
            for (String s : request.getOptionsIgnored()) {
                commentText.append("--"+s + " ");
            }
            commentText.append("ignoring; ");
        }
        if (!request.getOptionsInProperties().isEmpty()) {
            for (String s : request.getOptionsInProperties()) {
                commentText.append(s + " ");
            }
            commentText.append("configure in jmeter.properties ");
        }
        if (request.getLimitRate() != 0) {
            commentText.append(
                    "Please configure the limit rate in 'httpclient.socket.http.cps' of 'jmeter.properties(374 line), the value is "
                            + request.getLimitRate() + ";");
        }
        if (!request.getOptionsNoSupport().isEmpty()) {
            for (String s : request.getOptionsNoSupport()) {
                commentText.append("--"+s + " ");
            }
            commentText.append("not supported; ");
        }
        if (request.getNoproxy()!=null) {
            commentText.append("Please configure noproxy list in terminal and restart JMeter. ");
            commentText.append("Look: https://jmeter.apache.org/usermanual/get-started.html#proxy_server");
        }
        if (!request.getCaCert().isEmpty()) {
            commentText.append("Please configure the SSL file with CA certificates in 'SSL configuration' of 'system.properties(49 line)'. ");
            commentText.append("Look: https://jmeter.apache.org/usermanual/properties_reference.html#ssl_config");
        }
        return commentText.toString();
    }
}
