// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Testing;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Tests the bounds of an evaluation where the program, an import or a large value is involved.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EvaluationBoundsTests
{
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

	/// <summary>The time limit holds for a function that blocks its thread.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-006")]
	public async Task EvaluateAsync_ShouldGiveUpAFunctionThatBlocks()
	{
		// Arrange
		using ManualResetEventSlim release = new();
		LodeEvaluationOptions options = new()
		{
			Limits = new LodeLimits { HostTimeout = TimeSpan.FromMilliseconds(5) },
			HostFunctions = Blocking(release),
		};

		// Act and assert
		await Patiently(() => Evaluation.AssertErrorAsync("v: (host.block())", "GBLD0029", 1, 5, options)).ConfigureAwait(true);
		release.Set();
	}

	/// <summary>The time limit holds for a resolver that blocks its thread.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-016")]
	public async Task EvaluateAsync_ShouldGiveUpAResolverThatBlocks()
	{
		// Arrange
		using ManualResetEventSlim release = new();
		LodeEvaluationOptions options = new()
		{
			Limits = new LodeLimits { ResolveTimeout = TimeSpan.FromMilliseconds(5) },
			ImportResolver = new BlockingResolver(release),
		};

		// Act and assert
		await Patiently(() => Evaluation.AssertCodeAsync("import \"a.lode\" as a\nv: (a)", "GBLD0025", options)).ConfigureAwait(true);
		release.Set();
	}

	/// <summary>Cancellation is seen while a function blocks its thread.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-006")]
	public async Task EvaluateAsync_ShouldBeCancelledWhileAFunctionBlocks()
	{
		// Arrange
		using ManualResetEventSlim release = new();
		using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(100));
		LodeEvaluationOptions options = new() { HostFunctions = Blocking(release) };

		// Act
		Task<Exception?> evaluation = Task.Run(
			() => Record.ExceptionAsync(() => LodeEvaluator.EvaluateAsync("v: (host.block())"u8.ToArray(), options, cancellation.Token).AsTask()).AsTask(),
			TestContext.Current.CancellationToken);
		Exception? exception = await evaluation.WaitAsync(_patience, TestContext.Current.CancellationToken).ConfigureAwait(true);
		release.Set();

		// Assert
		Assert.IsType<OperationCanceledException>(exception, exactMatch: false);
	}

	/// <summary>A flag that a pattern sets at its end does not change how the rest of it is measured.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-011")]
	public Task EvaluateAsync_ShouldMeasureRepeatedSpacesBeforeAFlag()
		=> Evaluation.AssertCodeAsync("v: (\"a\" =~ \"( {1000}){1000}(?x)\")", "GBLD0026");

	/// <summary>An imported document is read with the values that are left.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-007")]
	public async Task EvaluateAsync_ShouldReadAnImportWithTheValuesThatAreLeft()
	{
		// Arrange
		FakeImportResolver resolver = new();
		resolver.Documents.Add("a.lode", "l: [" + string.Join(", ", Enumerable.Repeat("1", 20)) + "]");
		LodeEvaluationOptions options = new() { Limits = new LodeLimits { MaxNodes = 22 }, ImportResolver = resolver };

		// Act
		LodeDiagnostic diagnostic = await Evaluation.AssertCodeAsync("import \"a.lode\" as a\nv: (len(a.l))", "GBLD0012", options).ConfigureAwait(true);

		// Assert
		Assert.Equal("a.lode", diagnostic.Source);
		Assert.Contains("22", diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>A key written after a spread that gave it is the duplicate that is reported.</summary>
	/// <param name="document">The document.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-016")]
	[InlineData("let c: {x: 1}\nm { ...c; x: 2 }")]
	[InlineData("let c: {x: {}}\nm { ...c; x.y: 2 }")]
	public Task EvaluateAsync_ShouldReportTheSecondKey(string document)
		=> Evaluation.AssertErrorAsync(document, "GBLD0302", 2, 11);

	/// <summary>A zero with a very small exponent adds no digits that the number cannot hold.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-007")]
	[InlineData("0e-1000000 + 1", "@decimal(\"1\")")]
	[InlineData("1 + 0e-1000000", "@decimal(\"1\")")]
	[InlineData("0e-1000000 - 1", "@decimal(\"-1\")")]
	[InlineData("0e-1000000 + 0", "@decimal(\"0\")")]
	public Task EvaluateAsync_ShouldAddAZeroWithAVerySmallExponent(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>Searching for a long separator costs steps in proportion to both lengths.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-005")]
	public Task EvaluateAsync_ShouldChargeASplitWithALongSeparator()
	{
		string document = "v: (split(\"" + new string('a', 100000) + "\", \"" + new string('a', 50000) + "b\"))";
		return Evaluation.AssertCodeAsync(document, "GBLD0016");
	}

	/// <summary>The warnings of the imports count towards the diagnostics of the operation.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-007")]
	public async Task EvaluateAsync_ShouldBoundTheWarningsOfAllDocuments()
	{
		// Arrange
		FakeImportResolver resolver = new();
		resolver.Documents.Add("a.lode", "// \u202E\nx: 1");
		LodeEvaluationOptions options = new() { Limits = new LodeLimits { MaxDiagnostics = 1 }, ImportResolver = resolver };

		// Act
		LodeReadResult result = await Evaluation.RunAsync("// \u202E\nimport \"a.lode\" as a\nv: (a.x)", options).ConfigureAwait(true);

		// Assert
		Assert.Equal(["GBLD0601", "GBLD0024"], result.Diagnostics.Select(d => d.Code));
	}

	private static LodeHostFunctions Blocking(ManualResetEventSlim release)
		=> Evaluation.Functions("host.block", (_, _) =>
		{
			// The token is ignored: the function stands for one that does not observe cancellation.
			release.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
			return ValueTask.FromResult<LodeNode>(new LodeNull());
		});

	private static Task Patiently(Func<Task> assertion)
		=> Task.Run(assertion, TestContext.Current.CancellationToken).WaitAsync(_patience, TestContext.Current.CancellationToken);
}
