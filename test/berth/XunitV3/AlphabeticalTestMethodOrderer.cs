// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Xunit.Tests;

/// <summary>
/// Orders the test methods of a class by their names, for examples whose tests build on each other.
/// </summary>
/// <remarks>
/// From xunit 4 a test case orderer only orders the cases of one method, such as the data rows of a theory; the order of
/// the methods of a class is that of its test method orderer.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit creates the orderer from its type, which the attribute on a public test class names.")]
public sealed class AlphabeticalTestMethodOrderer : ITestMethodOrderer
{
	/// <inheritdoc />
	public IReadOnlyCollection<TTestMethod?> OrderTestMethods<TTestMethod>(IReadOnlyCollection<TTestMethod?> testMethods)
		where TTestMethod : notnull, ITestMethod
	{
		return testMethods.OrderBy(testMethod => testMethod?.MethodName, StringComparer.Ordinal).ToImmutableList();
	}
}
