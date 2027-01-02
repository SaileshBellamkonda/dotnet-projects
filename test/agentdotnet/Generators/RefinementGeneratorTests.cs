// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.AgentDotNet.Generators;

/// <summary>
/// The generator driven over source text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefinementGeneratorTests
{
	private const string SAMPLE = """
		[Refinement(nameof(IsPositive))]
		public partial struct Positive
		{
			private static bool IsPositive(int value) => value > 0;
		}
		""";

	[Theory]
	[InlineData("partial class")]
	[InlineData("sealed partial class")]
	[InlineData("partial record")]
	[InlineData("partial struct")]
	[InlineData("readonly partial record struct")]
	public void Run_SupportedKind_CompilesWithoutErrors(string kind)
	{
		(IReadOnlyList<string> sources, IReadOnlyList<Diagnostic> diagnostics, IReadOnlyList<Diagnostic> errors) = GeneratorHarness.Run(
			$$"""
			[Refinement(nameof(IsShort))]
			public {{kind}} Code
			{
				private static bool IsShort(string value) => value.Length < 4;
			}
			""");

		Assert.Single(sources);
		Assert.Empty(diagnostics);
		Assert.Empty(errors);
	}

	[Fact]
	public void Run_NestedGenericTypeInANamespace_CompilesWithoutErrors()
	{
		(IReadOnlyList<string> sources, _, IReadOnlyList<Diagnostic> errors) = GeneratorHarness.Run(
			"""
			namespace Sample.Models
			{
				public partial class Outer<T>
				{
					[Refinement(nameof(IsSet))]
					public partial record struct Key<TKind>
					{
						private static bool IsSet(System.Guid value) => value != System.Guid.Empty;
					}
				}
			}
			""");

		Assert.Single(sources);
		Assert.Empty(errors);
	}

	[Theory]
	[InlineData("public struct Code { static bool Check(int value) => true; }")]
	[InlineData("public static partial class Code { static bool Check(int value) => true; }")]
	[InlineData("public partial class Code { }")]
	[InlineData("public partial class Code { static int Check(int value) => value; }")]
	[InlineData("public partial class Code { static bool Check(int value) => true; static bool Check(long value) => true; }")]
	[InlineData("public partial record Code(int Other) { static bool Check(int value) => true; }")]
	[InlineData("public partial class Code { public int Value; static bool Check(int value) => true; }")]
	[InlineData("public partial class Code { public Code(int other) { } static bool Check(int value) => true; }")]
	public void Run_TypeThatCannotBeCompleted_ReportsIt(string declaration)
	{
		(IReadOnlyList<string> sources, IReadOnlyList<Diagnostic> diagnostics, _) = GeneratorHarness.Run("[Refinement(\"Check\")]\n" + declaration);

		Assert.Empty(sources);
		Assert.Equal("GBAG201", Assert.Single(diagnostics).Id);
	}

	[Fact]
	public void Run_UnmarkedType_GeneratesNothing()
	{
		(IReadOnlyList<string> sources, IReadOnlyList<Diagnostic> diagnostics, _) = GeneratorHarness.Run("public partial class Code { }");

		Assert.Empty(sources);
		Assert.Empty(diagnostics);
	}

	[Fact]
	public void Run_AfterAnUnrelatedEdit_ReusesTheModel()
	{
		CSharpCompilation compilation = GeneratorHarness.Compile(SAMPLE);
		GeneratorDriver driver = GeneratorHarness.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken);

		driver = driver.RunGenerators(compilation.AddSyntaxTrees(GeneratorHarness.Parse("public class Unrelated { }")), TestContext.Current.CancellationToken);

		GeneratorRunResult result = driver.GetRunResult().Results.Single();
		Assert.All(
			result.TrackedSteps[RefinementGenerator.MODEL_STEP].SelectMany(static step => step.Outputs),
			static output => Assert.Contains(output.Reason, new[] { IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged }));
		Assert.All(
			result.TrackedOutputSteps.SelectMany(static step => step.Value).SelectMany(static step => step.Outputs),
			static output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason));
	}

	[Fact]
	public void Run_WithoutCsCheck_EmitsNoGenerator()
	{
		(IReadOnlyList<string> sources, _, IReadOnlyList<Diagnostic> errors) = GeneratorHarness.Run(SAMPLE);

		Assert.DoesNotContain("CsCheck", Assert.Single(sources), StringComparison.Ordinal);
		Assert.Empty(errors);
	}

	[Fact]
	public void Run_WithCsCheck_EmitsAGenerator()
	{
		(IReadOnlyList<string> sources, _, IReadOnlyList<Diagnostic> errors) = GeneratorHarness.Run(SAMPLE, withCsCheck: true);

		Assert.Contains("global::CsCheck.Gen<Positive> Generator", Assert.Single(sources), StringComparison.Ordinal);
		Assert.Empty(errors);
	}

	[Fact]
	public void Run_WithCsCheckAndAValueItCannotGenerate_EmitsNoGenerator()
	{
		(IReadOnlyList<string> sources, _, IReadOnlyList<Diagnostic> errors) = GeneratorHarness.Run(
			"""
			[Refinement(nameof(IsAbsolute))]
			public partial class Link
			{
				private static bool IsAbsolute(System.Uri value) => value.IsAbsoluteUri;
			}
			""",
			withCsCheck: true);

		Assert.DoesNotContain("CsCheck", Assert.Single(sources), StringComparison.Ordinal);
		Assert.Empty(errors);
	}
}
