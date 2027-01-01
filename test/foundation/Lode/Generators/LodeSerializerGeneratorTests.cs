// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Generators;

/// <summary>
/// Tests of <see cref="LodeSerializerGenerator"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LodeSerializerGeneratorTests
{
	/// <summary>A compilation with nothing to serialize gets no generated source and no diagnostic.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-005")]
	public void LodeSerializerGenerator_OnACompilationWithoutSerializableTypes_ShouldAddNothing()
	{
		// Arrange
		CSharpCompilation compilation = CSharpCompilation.Create(
			"Probe",
			[CSharpSyntaxTree.ParseText("public class Probe { }", cancellationToken: TestContext.Current.CancellationToken)],
			[MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		GeneratorDriver driver = CSharpGeneratorDriver.Create(new LodeSerializerGenerator());

		// Act
		GeneratorDriverRunResult result = driver.RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult();

		// Assert
		Assert.Empty(result.GeneratedTrees);
		Assert.Empty(result.Diagnostics);
		Assert.Null(Assert.Single(result.Results).Exception);
	}
}
