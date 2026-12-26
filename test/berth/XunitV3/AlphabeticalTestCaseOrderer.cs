// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Xunit.Tests;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit creates the orderer from its type, which the attribute on a public test class names.")]
public class AlphabeticalTestCaseOrderer : ITestCaseOrderer
{
	public IReadOnlyCollection<TTestCase> OrderTestCases<TTestCase>(IReadOnlyCollection<TTestCase> testCases)
		where TTestCase : notnull, ITestCase
	{
		return testCases.OrderBy(testCase => testCase.TestMethod?.MethodName).ToImmutableList();
	}
}
