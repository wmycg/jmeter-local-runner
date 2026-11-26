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

package org.apache.jmeter.engine;

import java.lang.reflect.InvocationTargetException;
import java.util.Collections;
import java.util.IdentityHashMap;
import java.util.Set;

import org.apache.jmeter.control.PlanReplaceableController;
import org.apache.jmeter.testelement.TestElement;
import org.apache.jmeter.util.JMeterUtils;
import org.apache.jorphan.collections.HashTree;
import org.apache.jorphan.collections.ListedHashTree;
import org.apache.jorphan.util.JMeterStopTestException;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * Prepares a test plan for execution using test elements and their children.
 */
public final class TestPlanCompiler {
    private static final Logger log = LoggerFactory.getLogger(TestPlanCompiler.class);

    public enum RunMode {
        AS_IS,
        IGNORING_TIMERS,
        VALIDATION
    }

    private TestPlanCompiler() {
    }

    /**
     * Removes disabled elements and expands replaceable controllers.
     *
     * @param plan the complete plan, including definitions referenced by module controllers
     * @return the tree to execute
     */
    public static ListedHashTree compile(HashTree plan) {
        return new Compilation(plan).compileBranch(plan);
    }

    private static final class Compilation {
        private final HashTree plan;
        private final Set<TestElement> replacements = Collections.newSetFromMap(new IdentityHashMap<>());

        private Compilation(HashTree plan) {
            this.plan = plan;
        }

        private ListedHashTree compileBranch(HashTree branch) {
            ListedHashTree compiled = new ListedHashTree();
            for (Object key : branch.list()) {
                TestElement element = (TestElement) key;
                if (!element.isEnabled()) {
                    continue;
                }
                HashTree children = branch.getTree(element);
                if (element instanceof PlanReplaceableController) {
                    expand(compiled, element, children);
                } else {
                    compiled.set(element, compileBranch(children));
                }
            }
            return compiled;
        }

        private void expand(HashTree compiled, TestElement element, HashTree children) {
            if (!replacements.add(element)) {
                throw new JMeterStopTestException("Circular controller reference: " + element.getName());
            }
            try {
                TestElement copy = (TestElement) element.clone();
                HashTree replacement = ((PlanReplaceableController) copy).getReplacementSubTree(plan);
                compiled.set(copy, compileBranch(replacement == null ? children : replacement));
            } finally {
                replacements.remove(element);
            }
        }
    }

    /**
     * Clones test elements before handing the tree to an engine.
     *
     * @param tree the compiled test plan
     * @return the cloned tree
     */
    public static ListedHashTree cloneForRun(HashTree tree) {
        return cloneForRun(tree, RunMode.AS_IS);
    }

    public static ListedHashTree cloneForRun(HashTree tree, RunMode mode) {
        TreeCloner cloner = switch (mode) {
            case AS_IS -> new TreeCloner(false);
            case IGNORING_TIMERS -> new TreeClonerNoTimer(false);
            case VALIDATION -> validationCloner();
        };
        tree.traverse(cloner);
        return cloner.getClonedTree();
    }

    private static TreeCloner validationCloner() {
        String className = JMeterUtils.getPropDefault("testplan_validation.tree_cloner_class",
                "org.apache.jmeter.validation.ComponentTreeClonerForValidation");
        try {
            Class<? extends TreeCloner> type = Class.forName(className, true, Thread.currentThread().getContextClassLoader())
                    .asSubclass(TreeCloner.class);
            return type.getConstructor(boolean.class).newInstance(false);
        } catch (ClassCastException | InstantiationException | IllegalAccessException | ClassNotFoundException
                | NoSuchMethodException | InvocationTargetException ex) {
            log.error("Could not instantiate validation tree cloner {}", className, ex);
            return new TreeClonerForValidation(false);
        }
    }
}
