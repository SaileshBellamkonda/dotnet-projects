// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Bundle;

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Conformance over the fixtures of the complete fixture tree of the ntc-templates collection that belong to a platform of the platform file: the vendor packs keep the
/// templates of those platforms only, so the 1,168 fixtures whose first directory names a listed platform are run, out of the 1,894 of the full tree. The filter is
/// the folder, not whether the catalog finds an entry. The environment variable <c>NTC_TEMPLATES_TESTS_DIR</c> says where the full tree lives. Without it each test in this
/// class is skipped and states the reason, so an absent tree can never be mistaken for a pass. Every fixture is a case of its own, identified as
/// <c>platform/command_directory/name</c>, and a failing case reports the fixture together with the first record and key that differ.
/// </summary>
/// <param name="conformance">The parser over the packs of the vendors, shared by the cases of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UpstreamFixtureConformanceTests(ConformanceParser conformance) : IClassFixture<ConformanceParser>
{
	private const string NOT_SET_ID = "(NTC_TEMPLATES_TESTS_DIR is not set)";

	/// <summary>
	/// Gets the identifiers of the fixtures of the full tree that belong to a listed platform, one test case each, or a single placeholder when the variable is not set (a theory
	/// without data is an error, not a skip).
	/// </summary>
	/// <returns>The identifiers in ordinal order.</returns>
	public static TheoryData<string> FixtureIds()
	{
		TheoryData<string> ids = [];
		string? root = ConformanceLocations.UpstreamFixturesDirectory;
		if (root is null)
		{
			ids.Add(NOT_SET_ID);
			return ids;
		}

		foreach (ConformanceFixture fixture in FixtureEnumerator.Enumerate(root, FixturePlatforms.Names()))
		{
			ids.Add(fixture.Id);
		}

		return ids;
	}

	/// <summary>The device output of a fixture of a listed platform, parsed by platform and command, gives exactly the expected records.</summary>
	/// <param name="fixtureId">The identifier of the fixture, <c>platform/command_directory/name</c>.</param>
	[Theory]
	[MemberData(nameof(FixtureIds))]
	public void TryParse_UpstreamFixture_ReproducesTheExpectedRecords(string fixtureId)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fixtureId);
		string? root = ConformanceLocations.UpstreamFixturesDirectory;
		Assert.SkipUnless(root is not null, ConformanceLocations.UPSTREAM_SKIP_REASON);
		ConformanceFixture fixture = ConformanceFixture.FromId(root!, fixtureId);

		// Act
		string? failure = FixtureRunner.Run(conformance.Parser, fixture);

		// Assert
		if (failure is not null)
		{
			Assert.Fail(failure);
		}
	}

	/// <summary>
	/// The fixtures of the listed platforms are 1,168 and every one has an entry in the catalog of a vendor pack; 20 of them resolve through an entry that names several
	/// templates and 12 expect no record at all (which the contract reports as an empty parse, or as a failed parse when the output is empty or holds blank lines only); none of the 12 is in the multi-template group.
	/// </summary>
	[Fact]
	public void Count_UpstreamFixtures_FallIntoTheGroupsOfTheContract()
	{
		// Arrange
		string? root = ConformanceLocations.UpstreamFixturesDirectory;
		Assert.SkipUnless(root is not null, ConformanceLocations.UPSTREAM_SKIP_REASON);
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(root!, FixturePlatforms.Names());

		// Act
		FixtureGroupCounts counts = FixtureGroups.Count(conformance.Provider, fixtures);

		// Assert
		Assert.Equal(1168, counts.Total);
		Assert.Equal(0, counts.WithoutEntry);
		Assert.Equal(20, counts.MultiTemplate);
		Assert.Equal(12, counts.EmptyExpected);
		Assert.Equal(0, counts.MultiTemplateAndEmptyExpected);
	}
}
