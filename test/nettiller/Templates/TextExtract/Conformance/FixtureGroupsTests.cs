// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Tests of the grouping of fixtures: those without a catalog entry, those whose entry names several templates, and those that expect no record.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FixtureGroupsTests
{
	private const string CATALOG = "catalog 1\nentry `plat` `show one` uses t1\nentry `plat` `show two` uses t1, t2\n";

	private static LibraryTemplateProvider Provider()
	{
		TemplateCatalog catalog = TemplateCatalog.Parse(CATALOG).Catalog!;
		return new LibraryTemplateProvider(new TemplateLibrary(catalog, static _ => null));
	}

	private static void Fixture(TemporaryDirectory directory, string id, string yaml)
	{
		directory.WriteText(id + ".raw", "output");
		directory.WriteText(id + ".yml", yaml);
	}

	/// <summary>Each fixture is counted in the groups it belongs to, and the overlap of the two groups is counted on its own.</summary>
	[Fact]
	public void Count_FixturesOfEveryGroup_CountsEachGroupAndTheOverlap()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		Fixture(directory, "plat/show_one/plain", "parsed_sample:\n  - a: \"1\"\n");
		Fixture(directory, "plat/show_two/joined", "parsed_sample:\n  - a: \"1\"\n");
		Fixture(directory, "plat/show_two/joined_and_empty", "parsed_sample: []\n");
		Fixture(directory, "plat/show_one/empty", "parsed_sample: []\n");
		Fixture(directory, "other/show_one/no_entry", "parsed_sample:\n  - a: \"1\"\n");
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(directory.FullPath);

		// Act
		FixtureGroupCounts counts = FixtureGroups.Count(Provider(), fixtures);

		// Assert
		Assert.Equal(new FixtureGroupCounts(Total: 5, WithoutEntry: 1, MultiTemplate: 2, EmptyExpected: 2, MultiTemplateAndEmptyExpected: 1), counts);
	}

	/// <summary>A tree without a fixture has no group.</summary>
	[Fact]
	public void Count_NoFixtures_AllCountsAreZero()
	{
		// Arrange & Act
		FixtureGroupCounts counts = FixtureGroups.Count(Provider(), []);

		// Assert
		Assert.Equal(default(FixtureGroupCounts), counts);
	}

	/// <summary>A fixture whose expected records are malformed is an error and not a silent miscount.</summary>
	[Fact]
	public void Count_MalformedExpectedFile_ThrowsInvalidDataException()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		Fixture(directory, "plat/show_one/broken", "parsed_sample: \"text\"\n");
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(directory.FullPath);
		LibraryTemplateProvider provider = Provider();

		// Act & Assert
		Assert.Throws<InvalidDataException>(() => FixtureGroups.Count(provider, fixtures));
	}

	/// <summary>Null arguments are refused with the name of the parameter.</summary>
	[Fact]
	public void Count_NullArguments_ThrowWithTheParameterName()
	{
		// Arrange & Act
		ArgumentNullException providerNull = Assert.Throws<ArgumentNullException>(() => FixtureGroups.Count(null!, []));
		ArgumentNullException fixturesNull = Assert.Throws<ArgumentNullException>(() => FixtureGroups.Count(Provider(), null!));

		// Assert
		Assert.Equal("provider", providerNull.ParamName);
		Assert.Equal("fixtures", fixturesNull.ParamName);
	}
}
