// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class FeatureVerbRuleTests
{
	/// <summary>
	/// Verifies, on the tree, that the methods that the collection builders declare start with a collection verb and that their properties are read-only; the rule fails when a listed interface is not found, so it cannot pass on
	/// an empty set.
	/// </summary>
	[Fact]
	public void CollectionBuilders_OnTheTree_ShouldDeclareCollectionVerbsAndReadOnlyProperties()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = LoadSources(root);

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders(files, FeatureVerbRules.CollectionBuilders);

		// Assert
		Assert.Equal(["IDriversBuilder", "ITemplatesBuilder"], FeatureVerbRules.CollectionBuilders);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Members of the collection builders that break the conventions", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies the members that a collection builder may declare: methods that start with Add, Remove or Update followed by a capital letter (or the bare verb), read-only properties, and members that its base interfaces declare,
	/// which are not read.
	/// </summary>
	[Fact]
	public void CheckCollectionBuilders_OnAllowedMembers_ReportsNothing()
	{
		// Arrange
		CSharpSourceFile builders = Source(
			"src/nettiller/Probe/Builders.cs",
			"namespace Probe; public interface IFeatureBuilder { IFeatureBuilder Replace(); string Name { get; set; } } public interface IDriversBuilder : IFeatureBuilder "
			+ "{ IDriversBuilder Add(string owner); IDriversBuilder Remove(string owner); IDriversBuilder RemoveGroup(string owner, string group); IDriversBuilder Update(string owner); IDriversBuilder UpdateAll(); "
			+ "int Count { get; } string Label => string.Empty; }");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["IDriversBuilder"]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a method of a collection builder that does not start with a collection verb is reported, with its name and the interface: another verb of the family (<c>Use</c>, <c>Configure</c>), a retired one
	/// (<c>Replace</c>), a name without a verb, and a name whose verb is followed by a lower-case letter.
	/// </summary>
	/// <param name="method">The method declaration.</param>
	[Theory]
	[InlineData("IDriversBuilder Replace(string owner);")]
	[InlineData("IDriversBuilder Set(string owner);")]
	[InlineData("IDriversBuilder UseDriver(string owner);")]
	[InlineData("IDriversBuilder ConfigureDrivers(string owner);")]
	[InlineData("IDriversBuilder Adds(string owner);")]
	[InlineData("IDriversBuilder Addition(string owner);")]
	[InlineData("IDriversBuilder Removed(string owner);")]
	[InlineData("IDriversBuilder updateAll();")]
	public void CheckCollectionBuilders_OnAMethodWithoutACollectionVerb_ReportsIt(string method)
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", $"namespace Probe; public interface IDriversBuilder {{ {method} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["IDriversBuilder"]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(FeatureVerbRules.RULE, violation.Rule);
		Assert.Equal("src/nettiller/Probe/Builders.cs", violation.File);
		Assert.Contains("IDriversBuilder.", violation.Detail, StringComparison.Ordinal);
		Assert.Contains("must start with Add, Remove or Update followed by a capital letter", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a property or indexer of a collection builder that can be written is reported: a setter or an init accessor, whatever the type.
	/// </summary>
	/// <param name="member">The member declaration.</param>
	[Theory]
	[InlineData("int Count { get; set; }")]
	[InlineData("string Label { get; init; }")]
	[InlineData("string Label { set; }")]
	[InlineData("string this[int index] { get; set; }")]
	public void CheckCollectionBuilders_OnAWritableProperty_ReportsIt(string member)
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", $"namespace Probe; public interface IDriversBuilder {{ {member} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["IDriversBuilder"]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("must be read-only", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rule reads every listed interface and fails on one that no source declares, so a rename or a deletion cannot make it pass on an empty set.
	/// </summary>
	[Fact]
	public void CheckCollectionBuilders_OnAListedInterfaceThatIsNotDeclared_ReportsIt()
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", "namespace Probe; public interface IDriversBuilder { IDriversBuilder Add(string owner); } public interface ITemplatesBuilder { ITemplatesBuilder Replace(string owner); }");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["IDriversBuilder", "ITemplatesBuilder", "IMissingBuilder"]);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("ITemplatesBuilder.Replace", violations[0].Detail, StringComparison.Ordinal);
		Assert.Contains("'IMissingBuilder' is not declared in the sources", violations[1].Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the members of the templates builder as the core declares them are accepted by the rule of the collection builders: four methods that start with Add, Remove or Update and one read-only property.
	/// </summary>
	[Fact]
	public void CheckCollectionBuilders_OnTheShapeOfTheTemplatesBuilder_ReportsNothing()
	{
		// Arrange
		CSharpSourceFile builders = Source(
			"src/nettiller/Probe/Builders.cs",
			"namespace Probe; public interface IFeatureBuilder { } public interface ITemplatesBuilder : IFeatureBuilder { IReadOnlyCollection<string> ReadableFormats { get; } ITemplatesBuilder AddPack(string owner, TemplatePack pack); "
			+ "ITemplatesBuilder RemovePack(string owner, string packId); ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content); "
			+ "ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName); }");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["ITemplatesBuilder"]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a templates builder that breaks the convention is reported against the interface: a method that does not start with a collection verb (a retired one, one of another verb of the family, one without a verb)
	/// and a property that can be written.
	/// </summary>
	/// <param name="member">The member declaration.</param>
	/// <param name="detailStart">The start of the text of the finding.</param>
	[Theory]
	[InlineData("ITemplatesBuilder ReplacePack(string owner, TemplatePack pack);", "ITemplatesBuilder.ReplacePack must start with Add, Remove or Update followed by a capital letter")]
	[InlineData("ITemplatesBuilder UseTemplates(string owner);", "ITemplatesBuilder.UseTemplates must start with Add, Remove or Update followed by a capital letter")]
	[InlineData("ITemplatesBuilder Templates(string owner);", "ITemplatesBuilder.Templates must start with Add, Remove or Update followed by a capital letter")]
	[InlineData("IReadOnlyCollection<string> ReadableFormats { get; set; }", "ITemplatesBuilder.ReadableFormats must be read-only")]
	[InlineData("IReadOnlyCollection<string> ReadableFormats { get; init; }", "ITemplatesBuilder.ReadableFormats must be read-only")]
	public void CheckCollectionBuilders_OnATemplatesBuilderThatBreaksTheConvention_ReportsItAgainstTheInterface(string member, string detailStart)
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", $"namespace Probe; public interface IFeatureBuilder {{ }} public interface ITemplatesBuilder : IFeatureBuilder {{ ITemplatesBuilder AddPack(string owner); {member} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["ITemplatesBuilder"]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(FeatureVerbRules.RULE, violation.Rule);
		Assert.Equal("src/nettiller/Probe/Builders.cs", violation.File);
		Assert.StartsWith(detailStart, violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies which names are helpers and not verbs, written as literals.
	/// </summary>
	[Fact]
	public void IsHelperName_OnNames_JudgesTheThreeHelpers()
	{
		// Arrange
		string[] helpers = ["RecordFeature", "RecordFinding", "RequireFeature"];
		string[] verbs = ["AddThing", "RecordFeatures", "recordfeature", "Record", "UseSshProtocol"];

		// Act
		string[] missed = [.. helpers.Where(static name => !FeatureVerbRules.IsHelperName(name))];
		string[] wrong = [.. verbs.Where(static name => FeatureVerbRules.IsHelperName(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}
}
