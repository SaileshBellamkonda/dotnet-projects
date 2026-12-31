// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.Lode.Generators;

/// <summary>
/// Tests of the outputs of the generator across edits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IncrementalTests
{
	private const string BASE = """
		namespace Probe;

		[LodePolymorphic]
		[LodeDerivedType(typeof(Circle), "Circle")]
		public abstract record Shape;

		[LodeSerializable(typeof(Shape))]
		public sealed partial class Context : LodeSerializerContext;
		""";

	/// <summary>Editing a derived type in another file rewrites the listing and the metadata.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-004")]
	public void EditOfADerivedTypeInAnotherFile_ShouldRewriteTheOutputs()
	{
		CSharpCompilation compilation = GeneratorHarness.Compile(BASE, "namespace Probe; public sealed record Circle(double R) : Shape;");
		GeneratorDriver driver = CSharpGeneratorDriver.Create(new LodeSerializerGenerator());
		driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
		SyntaxTree edited = CSharpSyntaxTree.ParseText(GeneratorHarness.USINGS + "namespace Probe; public sealed record Circle : Shape;", cancellationToken: TestContext.Current.CancellationToken);

		driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(compilation.SyntaxTrees[1], edited), TestContext.Current.CancellationToken);

		string output = string.Concat(driver.GetRunResult().GeneratedTrees.Select(t => t.GetText(TestContext.Current.CancellationToken).ToString()));
		Assert.Contains("payload: \"unit\"", output, StringComparison.Ordinal);
		Assert.DoesNotContain("value.R", output, StringComparison.Ordinal);
	}
}
