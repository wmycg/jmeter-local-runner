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

package org.apache.jmeter.report.dashboard

import com.fasterxml.jackson.databind.ObjectMapper
import org.apache.jmeter.junit.JMeterTestCase
import org.apache.jmeter.util.JMeterUtils
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.BeforeEach
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows
import org.junit.jupiter.api.io.TempDir
import org.junit.jupiter.api.parallel.Isolated
import java.io.File
import java.nio.file.Files
import java.nio.file.Path
import kotlin.io.path.ExperimentalPathApi
import kotlin.io.path.absolutePathString
import kotlin.io.path.copyToRecursively

@Isolated("modifies shared properties")
class ReportGeneratorTest : JMeterTestCase() {
    @TempDir
    lateinit var testDirectory: File

    private val outputDirectoryProperty = "jmeter.reportgenerator.outputdir"
    private val templateDirectoryProperty = "jmeter.reportgenerator.exporter.html.property.template_dir"
    private lateinit var savedProperties: Map<String, String?>

    @BeforeEach
    fun configureOutputDirectory() {
        savedProperties = listOf(outputDirectoryProperty, templateDirectoryProperty).associateWith(JMeterUtils::getProperty)
        JMeterUtils.setProperty(outputDirectoryProperty, testDirectory.absolutePath)
    }

    @AfterEach
    fun restoreProperties() {
        val properties = JMeterUtils.getJMeterProperties()
        savedProperties.forEach { (key, value) ->
            if (value == null) {
                properties.remove(key)
            } else {
                properties.setProperty(key, value)
            }
        }
    }

    /**
     * Combine the given path parts to one path with the correct path separator of the current platform.
     * The current JMeter bin directory will be prepended to the path.
     *
     * @param paths to be combined (should contain no path separators)
     * @return combined path as string
     */
    fun combine(vararg paths: String) =
        Path.of(JMeterUtils.getJMeterBinDir(), *paths).toString()

    @Test
    @OptIn(ExperimentalPathApi::class)
    fun `check that report generation succeeds from read-only templates`() {
        val roTemplate = testDirectory.toPath().resolve("report-template-ro")
        Path.of(combine("report-template")).copyToRecursively(
            roTemplate,
            followLinks = false,
            overwrite = true,
        )
        val roReport = testDirectory.toPath().resolve("report-from-ro-template")
        try {
            Files.walk(roTemplate).use { paths -> paths.forEach { it.toFile().setReadOnly() } }
            JMeterUtils.setProperty(templateDirectoryProperty, roTemplate.absolutePathString())
            JMeterUtils.setProperty(outputDirectoryProperty, roReport.absolutePathString())
            ReportGenerator(combine("testfiles", "HTMLReportTestFile.csv"), null).generate()
            assertReportStatistics(roReport.toFile())
        } finally {
            Files.walk(roTemplate).use { paths -> paths.forEach { it.toFile().setWritable(true) } }
        }
    }

    @Test
    fun `report generation creates statistics and arranges HTML and JavaScript files`() {
        ReportGenerator(combine("testfiles", "HTMLReportTestFile.csv"), null).generate()
        assertReportStatistics(testDirectory)
        assertTrue(File(testDirectory, "index.html").isFile, "index.html should be at the root")

        val pages = listOf("OverTime.html", "ResponseTimes.html", "Throughput.html", "CustomsGraphs.html")
        val scripts = listOf("dashboard.js", "graph.js", "dashboard-commons.js", "customGraph.js")
        for ((directory, names) in mapOf("content/pages" to pages, "content/js" to scripts)) {
            for (name in names) {
                val path = "$directory/$name"
                assertTrue(File(testDirectory, path).isFile) { "$path should exist" }
                assertFalse(File(testDirectory, name).exists()) { "$name should only appear at $path" }
            }
        }
    }

    private fun assertReportStatistics(reportDirectory: File) {
        val mapper = ObjectMapper()
        val expected = ReportGenerator::class.java.getResource("/org/apache/jmeter/gui/report/HTMLReportExpect.json")
        val expectedRoot = mapper.readTree(expected)
        val actualRoot = mapper.readTree(File(reportDirectory, "statistics.json"))
        assertEquals(expectedRoot, actualRoot, "test report json file")
    }

    @Test
    fun `check that report generation fails when format does not match and error is reported`() {
        assertThrows<GenerationException> {
            val reportGenerator = ReportGenerator(
                combine("testfiles", "HTMLReportFalseTestFile.csv"), null
            )
            reportGenerator.generate()
        }
        assertEquals("[]", testDirectory.list()?.contentDeepToString(), "testDirectory contents")
    }
}
