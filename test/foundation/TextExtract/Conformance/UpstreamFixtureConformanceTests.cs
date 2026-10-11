// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Applies gate (a) of section 11.2 of the TextExtract internals specification to the fixtures of the complete fixture tree that belong to a platform of the platform file: the
/// bundle keeps the templates of those platforms only, so the 1,168 fixtures whose platform folder (the first directory) is a listed
/// name are run, out of the 1,894 of the full tree; 20 of them resolve through an entry with several templates. The filter is the
/// folder, not whether the catalog finds an entry. The environment variable <c>NTC_TEMPLATES_TESTS_DIR</c> says where the full tree
/// lives. Without it each test in this class is skipped and states the reason, so an absent tree can never be mistaken for a pass.
/// Every fixture is a case of its own, identified as <c>platform/command_directory/name</c>, and a failing case reports the fixture
/// together with the first record and key that differ.
/// </summary>
/// <param name="bundle">The converted bundle, shared by the cases of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UpstreamFixtureConformanceTests(ConformanceBundle bundle) : IClassFixture<ConformanceBundle>
{
	private const string NOT_SET_ID = "(NTC_TEMPLATES_TESTS_DIR is not set)";

	/// <summary>Gets the identifiers of the fixtures of the full tree that belong to a listed platform, one test case each, or a single placeholder when the variable is not set (a theory without data is an error, not a skip).</summary>
	/// <returns>The identifiers in ordinal order.</returns>
	public static TheoryData<string> FixtureIds()
	{
		TheoryData<string> ids = new();
		string? root = ConformanceLocations.UpstreamFixturesDirectory;
		if (root is null)
		{
			ids.Add(NOT_SET_ID);
			return ids;
		}

		foreach (ConformanceFixture fixture in FixtureEnumerator.Enumerate(root, ConformancePlatforms.Names()))
		{
			ids.Add(fixture.Id);
		}

		return ids;
	}

	/// <summary>The device output of a fixture of a listed platform, run through the template set of its catalog entry, gives exactly the expected records.</summary>
	/// <param name="fixtureId">The identifier of the fixture, <c>platform/command_directory/name</c>.</param>
	[Theory]
	[MemberData(nameof(FixtureIds))]
	public void Extract_UpstreamFixture_ReproducesTheExpectedRecords(string fixtureId)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fixtureId);
		string? root = ConformanceLocations.UpstreamFixturesDirectory;
		Assert.SkipUnless(root is not null, ConformanceLocations.UPSTREAM_SKIP_REASON);
		ConformanceFixture fixture = ConformanceFixture.FromId(root!, fixtureId);

		// Act
		string? failure = FixtureRunner.Run(bundle.LibraryFor(fixture), fixture, TestContext.Current.CancellationToken);

		// Assert
		if (failure is not null)
		{
			Assert.Fail(failure);
		}
	}

	/// <summary>Appendix A.8: every fixture of a listed platform has a catalog entry, and 20 of them resolve through an entry that names several templates.</summary>
	[Fact]
	public void Find_UpstreamFixtures_TwentyResolveThroughAMultiTemplateEntry()
	{
		// Arrange
		string? root = ConformanceLocations.UpstreamFixturesDirectory;
		Assert.SkipUnless(root is not null, ConformanceLocations.UPSTREAM_SKIP_REASON);
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(root!, ConformancePlatforms.Names());

		// Act
		List<string> withoutEntry = [];
		int multiTemplate = 0;
		foreach (ConformanceFixture fixture in fixtures)
		{
			CatalogEntry? entry = bundle.FindEntry(fixture.Platform, fixture.Command);
			if (entry is null)
			{
				withoutEntry.Add(fixture.Id);
			}
			else if (entry.TemplateNames.Count > 1)
			{
				multiTemplate++;
			}
		}

		// Assert
		Assert.Empty(withoutEntry);
		Assert.Equal(1168, fixtures.Count);
		Assert.Equal(20, multiTemplate);
	}
}
