// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Testing;

/// <summary>
/// Evaluates inputs for the tests.
/// </summary>
/// <remarks>
/// <para>
/// A call into the library that throws fails the test by assertion.
/// </para>
/// </remarks>
internal static class Evaluation
{
	/// <summary>Evaluates a document and asserts that the call throws nothing.</summary>
	/// <param name="text">The document.</param>
	/// <param name="options">The options, or null for the defaults.</param>
	/// <returns>What the evaluation returned.</returns>
	public static async Task<LodeReadResult> RunAsync(string text, LodeEvaluationOptions? options = null)
	{
		LodeReadResult? result = null;
		Exception? exception = await Record.ExceptionAsync(async () =>
			result = await LodeEvaluator.EvaluateAsync(Encoding.UTF8.GetBytes(text), options, TestContext.Current.CancellationToken).ConfigureAwait(true)).ConfigureAwait(true);
		Assert.Null(exception);
		return result ?? throw new InvalidOperationException("The call returned nothing.");
	}

	/// <summary>Asserts that a document evaluates to the data of another.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The expected data, written as a data document.</param>
	/// <param name="options">The options, or null for the defaults.</param>
	/// <returns>A task.</returns>
	public static async Task AssertDataAsync(string text, string expected, LodeEvaluationOptions? options = null)
	{
		LodeReadResult result = await RunAsync(text, options).ConfigureAwait(true);
		Assert.Empty(result.Diagnostics);
		LodeNode document = Assert.IsType<LodeNode>(result.Document, exactMatch: false);
		Assert.Equal(LodeNotation.Of(Data(expected)), LodeNotation.Of(document));
	}

	/// <summary>Asserts the value of an expression.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The expected value, written as data.</param>
	/// <returns>A task.</returns>
	public static Task AssertValueAsync(string expression, string expected)
		=> AssertDataAsync("v: (" + expression + ")", "v: " + expected);

	/// <summary>Asserts a failed evaluation with exactly one diagnostic and returns it.</summary>
	/// <param name="text">The document.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <param name="options">The options, or null for the defaults.</param>
	/// <returns>The diagnostic.</returns>
	public static async Task<LodeDiagnostic> AssertErrorAsync(string text, string code, int line, int column, LodeEvaluationOptions? options = null)
	{
		LodeReadResult result = await RunAsync(text, options).ConfigureAwait(true);
		Assert.Null(result.Document);
		LodeDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal((code, line, column), (diagnostic.Code, diagnostic.Line, diagnostic.Column));
		return diagnostic;
	}

	/// <summary>Asserts a failed evaluation with exactly one diagnostic of a code.</summary>
	/// <param name="text">The document.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="options">The options, or null for the defaults.</param>
	/// <returns>The diagnostic.</returns>
	public static async Task<LodeDiagnostic> AssertCodeAsync(string text, string code, LodeEvaluationOptions? options = null)
	{
		LodeReadResult result = await RunAsync(text, options).ConfigureAwait(true);
		Assert.Null(result.Document);
		LodeDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(code, diagnostic.Code);
		return diagnostic;
	}

	/// <summary>Registers a function and asserts that the registration throws nothing.</summary>
	/// <param name="name">The name.</param>
	/// <param name="function">The function.</param>
	/// <returns>A registry that holds the function.</returns>
	public static LodeHostFunctions Functions(string name, LodeHostFunction function)
	{
		LodeHostFunctions functions = new();
		Exception? exception = Record.Exception(() => functions.Register(name, function));
		Assert.Null(exception);
		return functions;
	}

	/// <summary>Reads a data document that is expected to be valid.</summary>
	/// <param name="text">The document.</param>
	/// <returns>The data.</returns>
	public static LodeNode Data(string text)
	{
		Utf8LodeReader reader = new(Encoding.UTF8.GetBytes(text));
		LodeReadResult result = reader.ReadDocument();
		Assert.Empty(result.Diagnostics);
		return Assert.IsType<LodeNode>(result.Document, exactMatch: false);
	}
}
