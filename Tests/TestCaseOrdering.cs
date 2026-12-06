using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

// Execution order is otherwise derived from framework internals and shifts whenever types are
// renamed. Tests here share a single cached world (WorldAllocator), so ordering is observable:
// pin it to (class, then method) to keep runs reproducible with each class kept contiguous.
[assembly: TestCaseOrderer("Cerulion.Tests.ClassMethodTestCaseOrderer", "Tests")]
[assembly: TestCollectionOrderer("Cerulion.Tests.AlphabeticalTestCollectionOrderer", "Tests")]

namespace Cerulion.Tests;

public class ClassMethodTestCaseOrderer : ITestCaseOrderer
{
    public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases) where TTestCase : ITestCase
    {
        return testCases
            .OrderBy(testCase => testCase.TestMethod.TestClass.Class.Name, StringComparer.Ordinal)
            .ThenBy(testCase => testCase.TestMethod.Method.Name, StringComparer.Ordinal);
    }
}

public class AlphabeticalTestCollectionOrderer : ITestCollectionOrderer
{
    public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> testCollections)
    {
        return testCollections.OrderBy(collection => collection.DisplayName, StringComparer.Ordinal);
    }
}
