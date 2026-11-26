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

package org.apache.jmeter.util;

import java.beans.PropertyDescriptor;
import java.util.ResourceBundle;

import org.apache.jmeter.testbeans.BeanInfoSupport;
import org.apache.jmeter.testbeans.TestBean;

/**
 * Defines the common BSF and JSR223 property metadata.
 */
public abstract class ScriptingBeanInfoSupport extends BeanInfoSupport {

    static final String FALSE_AS_STRING = "false";
    static final String TRUE_AS_STRING = "true";

    protected ScriptingBeanInfoSupport(Class<? extends TestBean> beanClass, String[] languageTags) {
        this(beanClass, languageTags, null);
    }

    protected ScriptingBeanInfoSupport(Class<? extends TestBean> beanClass, String[] languageTags, ResourceBundle rb) {
        super(beanClass);
        PropertyDescriptor p;

        p = property("scriptLanguage"); // $NON-NLS-1$
        p.setValue(NOT_UNDEFINED, true);
        if (JSR223TestElement.class.isAssignableFrom(beanClass) ) {
            p.setValue(DEFAULT, "groovy"); // $NON-NLS-1$
        } else {
            p.setValue(DEFAULT, ""); // $NON-NLS-1$
        }
        if (rb != null) {
            p.setValue(RESOURCE_BUNDLE, rb);
        }

        p.setValue(TAGS, languageTags);

        createPropertyGroup("scriptingLanguage", // $NON-NLS-1$
                new String[] { "scriptLanguage" }); // $NON-NLS-1$

        p = property("parameters"); // $NON-NLS-1$
        p.setValue(NOT_UNDEFINED, true);
        p.setValue(DEFAULT, ""); // $NON-NLS-1$

        createPropertyGroup("parameterGroup", // $NON-NLS-1$
                new String[] { "parameters" }); // $NON-NLS-1$

        p = property("filename", PropertyKind.FILE); // $NON-NLS-1$
        p.setValue(NOT_UNDEFINED, true);
        p.setValue(DEFAULT, ""); // $NON-NLS-1$

        createPropertyGroup("filenameGroup",  // $NON-NLS-1$
                new String[] { "filename" }); // $NON-NLS-1$

        if (JSR223TestElement.class.isAssignableFrom(beanClass) ) {
            p = property("cacheKey", PropertyKind.BOOLEAN); // $NON-NLS-1$
            p.setValue(NOT_UNDEFINED, true);
            p.setValue(NOT_OTHER, true);
            p.setValue(DEFAULT, TRUE_AS_STRING); // $NON-NLS-1$
            p.setValue(TAGS, new String[]{TRUE_AS_STRING,FALSE_AS_STRING});
            createPropertyGroup("cacheKey_group", // $NON-NLS-1$
                new String[] { "cacheKey" }); // $NON-NLS-1$
        }

        p = property("script", PropertyKind.MULTILINE); // $NON-NLS-1$
        p.setValue(NOT_UNDEFINED, true);
        p.setValue(DEFAULT, ""); // $NON-NLS-1$

        createPropertyGroup("scripting", // $NON-NLS-1$
                new String[] { "script" }); // $NON-NLS-1$

    }
}
