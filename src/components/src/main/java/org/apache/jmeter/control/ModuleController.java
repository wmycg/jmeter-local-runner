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

package org.apache.jmeter.control;

import java.util.List;

import org.apache.jmeter.testelement.TestElement;
import org.apache.jmeter.testelement.property.CollectionProperty;
import org.apache.jorphan.collections.HashTree;
import org.apache.jorphan.collections.ListedHashTree;
import org.apache.jorphan.util.JMeterStopTestException;

/**
 * Runs a controller from another part of the test plan.
 */
public class ModuleController extends GenericController implements PlanReplaceableController {
    private static final long serialVersionUID = 240L;
    private static final String NODE_PATH = "ModuleController.node_path";

    private transient TestElement selectedElement;

    @Override
    public Object clone() {
        ModuleController clone = (ModuleController) super.clone();
        clone.selectedElement = selectedElement;
        return clone;
    }

    /**
     * Records the target selected in an editor and its serialized path.
     *
     * @param element the target test element
     * @param path the path including the legacy synthetic root name
     */
    public void setSelectedElement(TestElement element, List<String> path) {
        selectedElement = element;
        setProperty(new CollectionProperty(NODE_PATH, path));
    }

    public List<?> getNodePath() {
        return (List<?>) getProperty(NODE_PATH).getObjectValue();
    }

    /**
     * Finds the last matching target in the test plan, as in the legacy editor.
     *
     * @param plan the test plan
     * @return the target, or {@code null} if it cannot be found
     */
    public TestElement findTarget(HashTree plan) {
        if (selectedElement != null && findChildren(plan, selectedElement) != null) {
            return selectedElement;
        }
        List<?> path = getNodePath();
        if (path == null || path.size() < 2) {
            return null;
        }
        return findTarget(plan, path, 1);
    }

    private static TestElement findTarget(HashTree tree, List<?> path, int level) {
        TestElement target = null;
        for (Object key : tree.list()) {
            TestElement element = (TestElement) key;
            if (!(element instanceof ModuleController) && element.getName().equals(path.get(level).toString())) {
                TestElement match = level == path.size() - 1 ? element
                        : findTarget(tree.getTree(element), path, level + 1);
                if (match != null) {
                    target = match;
                }
            }
        }
        return target;
    }

    private static HashTree findChildren(HashTree tree, TestElement target) {
        for (Object key : tree.list()) {
            HashTree children = tree.getTree(key);
            if (key == target) {
                return children;
            }
            HashTree match = findChildren(children, target);
            if (match != null) {
                return match;
            }
        }
        return null;
    }

    @Override
    public HashTree getReplacementSubTree(HashTree plan) {
        TestElement target = findTarget(plan);
        if (target == null) {
            throw new JMeterStopTestException("ModuleController " + getName()
                    + " has no selected controller. Check the path to the target controller.");
        }
        HashTree children = findChildren(plan, target);
        if (!target.isEnabled()) {
            target = (TestElement) target.clone();
            target.setEnabled(true);
        }
        ListedHashTree replacement = new ListedHashTree();
        replacement.set(target, children);
        return replacement;
    }
}
