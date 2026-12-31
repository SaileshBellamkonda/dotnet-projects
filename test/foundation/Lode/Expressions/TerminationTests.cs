// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Lode.Expressions.Testing;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Tests that documents and functions built to run long end within the limits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerminationTests
{
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(20);

	/// <summary>A very long chain of references is followed without exhausting the stack.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-001")]
	public async Task EvaluateAsync_ShouldFollowAVeryLongChainOfReferences()
	{
		// Arrange
		const int LENGTH = 50000;
		string document = Chain(LENGTH);
		LodeEvaluationOptions options = new() { Limits = new LodeLimits { MaxEvaluationDepth = LENGTH * 4 } };

		// Act
		LodeReadResult result = await Task.Run(() => Evaluation.RunAsync(document, options), TestContext.Current.CancellationToken)
			.WaitAsync(_patience, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Assert
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>Values that double with every declaration stop at the number of values.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-007")]
	public async Task EvaluateAsync_ShouldStopValuesThatDoubleWithEveryDeclaration()
	{
		// Arrange
		string document = "let a0: [1, 1]\n"
			+ string.Concat(Enumerable.Range(1, 60).Select(index => FormattableString.Invariant($"let a{index}: (a{index - 1} + a{index - 1})\n")))
			+ "v: (len(a60))";

		// Act and assert
		await Task.Run(() => Evaluation.AssertCodeAsync(document, "GBLD0012"), TestContext.Current.CancellationToken).WaitAsync(_patience, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	/// <summary>Taking an element or a key over and over costs the same each time.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-006")]
	public async Task EvaluateAsync_ShouldTakeAStepWithoutReadingTheListOrMapAgain()
	{
		// Arrange
		const int LENGTH = 100000;
		string keys = string.Join("; ", Enumerable.Range(0, LENGTH).Select(index => FormattableString.Invariant($"k{index}: 0")));
		// The list and the map stand after their uses, so the steps find them before their values are computed.
		string document = "let s: [" + string.Join(", ", Enumerable.Repeat("0", LENGTH)) + "]\n"
			+ "a: (len([for i in s: items[0]]))\n"
			+ "b: (len([for i in s: m.added]))\n"
			+ "items: [" + string.Join(", ", Enumerable.Repeat("7", LENGTH)) + "]\n"
			+ "m: {" + keys + "; ...$.extra}\n"
			+ "extra: {added: 1}";
		LodeEvaluationOptions options = new() { Limits = new LodeLimits { MaxExpressionSteps = 10_000_000 } };

		// Act
		LodeReadResult result = await Task.Run(() => Evaluation.RunAsync(document, options), TestContext.Current.CancellationToken)
			.WaitAsync(_patience, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Assert
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>White space that a pattern tells the engine to ignore does not hide what a count repeats.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-011")]
	public Task EvaluateAsync_ShouldMeasureARepetitionAcrossIgnoredWhiteSpace()
		=> Evaluation.AssertCodeAsync("v: (\"a\" =~ \"(?x)(abcdefghijklmnopqrst) {60}\")", "GBLD0026");

	/// <summary>A function that ignores its token is given up.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-011")]
	public async Task EvaluateAsync_ShouldGiveUpAFunctionThatIgnoresItsToken()
	{
		// Arrange
		TaskCompletionSource<LodeNode> never = new();
		LodeEvaluationOptions options = new()
		{
			Limits = new LodeLimits { HostTimeout = TimeSpan.FromMilliseconds(5) },
			HostFunctions = Evaluation.Functions("host.wait", (_, _) => new ValueTask<LodeNode>(never.Task)),
		};

		// Act and assert
		await Evaluation.AssertErrorAsync("v: (host.wait())", "GBLD0029", 1, 5, options).WaitAsync(_patience, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	// Entries that each refer to the next, with a number at the end.
	private static string Chain(int length)
	{
		StringBuilder document = new();
		for (int index = 0; index < length; index++)
		{
			document.Append(CultureInfo.InvariantCulture, $"e{index}: (e{index + 1})\n");
		}

		document.Append(CultureInfo.InvariantCulture, $"e{length}: 1");
		return document.ToString();
	}
}
