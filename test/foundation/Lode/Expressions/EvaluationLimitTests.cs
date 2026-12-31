// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Globalization;
using System.Text;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Testing;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// The limits of evaluation.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the same documents each run.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class EvaluationLimitTests
{
	/// <summary>A chain within the evaluation depth evaluates.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-001")]
	[Trait("Category", "Pending")]
	public Task Evaluate_ShouldEvaluateAChainWithinTheDepth()
		=> Evaluation.AssertDataAsync("v: (1 + 1 + 1)", "v: 3", Options(new LodeLimits { MaxEvaluationDepth = 8 }));

	/// <summary>A chain of operators beyond the evaluation depth is refused.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-001")]
	public Task Evaluate_ShouldRefuseAChainOfOperatorsBeyondTheDepth()
		=> Evaluation.AssertCodeAsync("v: (" + Chain(20) + ")", "GBLD0028", Options(new LodeLimits { MaxEvaluationDepth = 8 }));

	/// <summary>A chain of references beyond the evaluation depth is refused.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-001")]
	[Trait("Category", "Pending")]
	public Task Evaluate_ShouldRefuseAChainOfReferencesBeyondTheDepth()
		=> Evaluation.AssertCodeAsync(References(20, targetFirst: false), "GBLD0028", Options(new LodeLimits { MaxEvaluationDepth = 8 }));

	/// <summary>The order of the entries does not change whether the depth is breached.</summary>
	/// <param name="targetFirst">Whether the target is written first.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-ELIMIT-002")]
	[Trait("Category", "Pending")]
	[InlineData(true)]
	[InlineData(false)]
	public Task Evaluate_ShouldCountDepthTheSameInEitherOrder(bool targetFirst)
		=> Evaluation.AssertCodeAsync(References(20, targetFirst), "GBLD0028", Options(new LodeLimits { MaxEvaluationDepth = 8 }));

	/// <summary>A left-deep chain reaches the depth limit and never the stack.</summary>
	/// <param name="operators">The number of operators.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-ELIMIT-003")]
	[InlineData(100000)]
	[InlineData(600)]
	public async Task Evaluate_ShouldRefuseADeepChainWithTheDepthCode(int operators)
	{
		// Act
		LodeDiagnostic diagnostic = await Evaluation.AssertCodeAsync("v: (" + Chain(operators) + ")", "GBLD0028");

		// Assert
		Assert.Equal(1, diagnostic.Line);
	}

	/// <summary>The operators of one expression are bounded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-004")]
	[Trait("Category", "Pending")]
	public Task Evaluate_ShouldAllowTheLargestNumberOfOperators()
		=> Evaluation.AssertDataAsync("v: (1 + 1 + 1 + 1)", "v: 4", Options(new LodeLimits { MaxExpressionOperators = 3 }));

	/// <summary>The operator beyond the limit is reported.</summary>
	/// <param name="document">The document.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-ELIMIT-004")]
	[InlineData("v: (1 + 1 + 1 + 1 + 1)", 19)]
	[InlineData("type T: 1 | 2 | 3 | 4 | 5", 23)]
	public Task Evaluate_ShouldRefuseOneOperatorTooMany(string document, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0020", 1, column, Options(new LodeLimits { MaxExpressionOperators = 3 }));

	/// <summary>The evaluation steps are bounded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-005")]
	[Trait("Category", "Pending")]
	public async Task Evaluate_ShouldBoundTheSteps()
	{
		// Act
		LodeDiagnostic diagnostic = await Evaluation.AssertCodeAsync(
			"let l: [" + Numbers(100) + "]\nv: ([for x in l: x + 1])",
			"GBLD0016",
			Options(new LodeLimits { MaxExpressionSteps = 50 }));

		// Assert
		Assert.Equal(2, diagnostic.Line);
	}

	/// <summary>Nested comprehensions end at the number of values.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-006")]
	[Trait("Category", "Pending")]
	public async Task Evaluate_ShouldEndNestedComprehensions()
	{
		// Arrange
		string document = "let l: [" + Numbers(100) + "]\nv: ([for a in l: [for b in l: [for c in l: [for d in l: 0]]]])";
		Stopwatch watch = Stopwatch.StartNew();

		// Act
		await Evaluation.AssertCodeAsync(document, "GBLD0012");

		// Assert
		Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
	}

	/// <summary>A value copied through a reference counts again.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-007")]
	[Trait("Category", "Pending")]
	public Task Evaluate_ShouldCountCopiesAsValues()
		=> Evaluation.AssertCodeAsync(
			"let a: [1,2,3,4,5,6,7,8,9,10]\nlet b: [a,a,a,a,a,a,a,a,a,a]\nlet c: [b,b,b,b,b,b,b,b,b,b]",
			"GBLD0012",
			Options(new LodeLimits { MaxNodes = 1000 }));

	/// <summary>A string that would be too long is not built.</summary>
	/// <param name="maxString">The largest string, or 0 for the default.</param>
	/// <param name="maxComputed">The largest computed bytes, or 0 for the default.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-ELIMIT-008")]
	[Trait("Category", "Pending")]
	[InlineData(0, 0, "GBLD0013", 14, 15)]
	[InlineData(67108864, 1048576, "GBLD0021", 11, 14)]
	public async Task Evaluate_ShouldStopDoublingBeforeAllocating(int maxString, long maxComputed, string code, int line, int column)
	{
		// Arrange
		LodeLimits limits = maxString == 0 ? new LodeLimits() : new LodeLimits { MaxStringBytes = maxString, MaxComputedBytes = maxComputed };
		StringBuilder document = new("let s0: \"" + new string('x', 1024) + "\"");
		for (int index = 1; index <= 30; index++)
		{
			document.Append(CultureInfo.InvariantCulture, $"\nlet s{index}: (s{index - 1} + s{index - 1})");
		}

		long before = GC.GetAllocatedBytesForCurrentThread();

		// Act
		await Evaluation.AssertErrorAsync(document.ToString(), code, line, column, Options(limits));

		// Assert
		Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 64 * 1024 * 1024);
	}

	/// <summary>A number that would be too long is not written out.</summary>
	/// <param name="expression">The expression.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-ELIMIT-009")]
	[Trait("Category", "Pending")]
	[InlineData("1e999999999 + 1.5")]
	[InlineData("1e999999999 * 1.5")]
	public async Task Evaluate_ShouldRefuseAHugeResultBeforeWritingIt(string expression)
	{
		// Arrange
		long before = GC.GetAllocatedBytesForCurrentThread();

		// Act
		await Evaluation.AssertCodeAsync("v: (" + expression + ")", "GBLD0015");

		// Assert
		Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 16 * 1024 * 1024);
	}

	/// <summary>Repeated squaring ends at the length of a number.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-009")]
	[Trait("Category", "Pending")]
	public Task Evaluate_ShouldRefuseSquaringALargeInteger()
		=> Evaluation.AssertCodeAsync("let a: " + new string('7', 1000) + "\nlet b: (a * a)\nlet c: (b * b)", "GBLD0015");

	/// <summary>A comparison does not write out the digits of an exponent.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-009")]
	[Trait("Category", "Pending")]
	public Task Evaluate_ShouldCompareAHugeNumber()
		=> Evaluation.AssertValueAsync("1e999999999 > 1.0", "true");

	/// <summary>The length of a pattern is bounded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-010")]
	[Trait("Category", "Pending")]
	public async Task Evaluate_ShouldBoundTheLengthOfAPattern()
	{
		// Arrange
		LodeEvaluationOptions options = Options(new LodeLimits { MaxPatternBytes = 4 });

		// Act and assert
		await Evaluation.AssertDataAsync("v: (\"a\" =~ \"abcd\")", "v: false", options);
		await Evaluation.AssertCodeAsync("v: (\"a\" =~ \"abcde\")", "GBLD0022", options);
	}

	/// <summary>A pattern at the largest size evaluates.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-011")]
	[Trait("Category", "Pending")]
	public Task Evaluate_ShouldAllowTheLargestPattern()
		=> Evaluation.AssertValueAsync("\"a\" =~ \"a{1000}\"", "false");

	/// <summary>A pattern that is too large is never built.</summary>
	/// <param name="pattern">The pattern.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-ELIMIT-011")]
	[Trait("Category", "Pending")]
	[InlineData("a{1001}")]
	[InlineData("(a{100}){100}")]
	[InlineData("a{1000000000}")]
	public Task Evaluate_ShouldRefuseALargePattern(string pattern)
		=> Evaluation.AssertCodeAsync("v: (\"a\" =~ \"" + pattern + "\")", "GBLD0026");

	/// <summary>The number of distinct patterns is bounded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-012")]
	[Trait("Category", "Pending")]
	public async Task Evaluate_ShouldBoundTheNumberOfPatterns()
	{
		// Arrange
		LodeEvaluationOptions options = Options(new LodeLimits { MaxPatterns = 2 });

		// Act and assert
		await Evaluation.AssertDataAsync("a: (\"x\" =~ \"p\")\nb: (\"x\" =~ \"p\")\nc: (\"x\" =~ \"p\")", "a: false\nb: false\nc: false", options);
		await Evaluation.AssertCodeAsync("a: (\"x\" =~ \"p\")\nb: (\"x\" =~ \"q\")\nc: (\"x\" =~ \"r\")", "GBLD0027", options);
	}

	/// <summary>Matching takes time that grows linearly with the input.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-013")]
	[Trait("Category", "Pending")]
	public async Task Evaluate_ShouldMatchInLinearTime()
	{
		// Arrange
		Stopwatch watch = Stopwatch.StartNew();

		// Act
		await Evaluation.AssertValueAsync("\"" + new string('a', 100000) + "!\" =~ \"^(a+)+$\"", "false");

		// Assert
		Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
	}

	/// <summary>A computed value obeys the depth and key limits.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-014")]
	[Trait("Category", "Pending")]
	public async Task Evaluate_ShouldCheckTheDepthAndKeysOfComputedValues()
	{
		// Arrange
		LodeLimits limits = new() { MaxDepth = 3, MaxKeyBytes = 4 };
		LodeEvaluationOptions options = new()
		{
			Limits = limits,
			HostFunctions = Evaluation.Functions("host.f", static (_, _) => ValueTask.FromResult(Evaluation.Data("abcde: 1"))),
		};

		// Act and assert
		await Evaluation.AssertErrorAsync("let a: {b: {c: 1}}\nm: {n: a}", "GBLD0011", 2, 8, options);
		await Evaluation.AssertErrorAsync("v: (host.f())", "GBLD0014", 1, 5, options);
	}

	/// <summary>Every generated document ends with a result or diagnostics.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-ELIMIT-015")]
	[Trait("Category", "Pending")]
	public async Task Evaluate_ShouldEndOnGeneratedInput()
	{
		// Arrange
		Random random = new(20260101);
		List<string> documents = [.. Enumerable.Range(0, 10000).Select(_ => Generate(random))];

		// Act
		List<string> slow = await SlowDocumentsAsync(documents);

		// Assert
		Assert.Empty(slow);
	}

	private static async Task<List<string>> SlowDocumentsAsync(List<string> documents)
	{
		List<string> slow = [];
		foreach (string document in documents)
		{
			Stopwatch watch = Stopwatch.StartNew();
			await Evaluation.RunAsync(document).ConfigureAwait(true);
			if (watch.Elapsed > TimeSpan.FromSeconds(1))
			{
				slow.Add(document);
			}
		}

		return slow;
	}

	private static string Generate(Random random)
	{
		StringBuilder document = new("let l: [1, 2, 3]");
		int entries = random.Next(1, 8);
		for (int entry = 0; entry < entries; entry++)
		{
			string other = "k" + random.Next(0, entries).ToString(CultureInfo.InvariantCulture);
			string value = random.Next(0, 6) switch
			{
				0 => other,
				1 => "[..." + other + "]",
				2 => "([for x in l: x + " + other + "])",
				3 => "(" + other + " + " + other + ")",
				4 => "{ ..." + other + "; z: 1 }",
				_ => "[l, " + other + "]",
			};
			document.Append(CultureInfo.InvariantCulture, $"\nk{entry}: {value}");
		}

		return document.ToString();
	}

	private static LodeEvaluationOptions Options(LodeLimits limits)
		=> new() { Limits = limits };

	private static string Chain(int operators)
		=> string.Concat(Enumerable.Repeat("1 + ", operators)) + "1";

	private static string Numbers(int count)
		=> string.Join(", ", Enumerable.Range(1, count));

	private static string References(int count, bool targetFirst)
	{
		IEnumerable<string> entries = Enumerable.Range(0, count)
			.Select(index => $"e{index}: (e{index + 1})")
			.Append($"e{count}: 1");
		return string.Join('\n', targetFirst ? entries.Reverse() : entries);
	}
}
