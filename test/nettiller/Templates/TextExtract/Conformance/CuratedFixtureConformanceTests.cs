// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Conformance over the curated fixtures that the repository keeps (112 of the 1,168 of the listed platforms; the full collection has 1,894): every recorded device output reproduces
/// its expected records through <see cref="TextExtractCliOutputParser"/> over the templates of the vendor packs. One case per fixture, named by
/// <c>platform/command_directory/name</c>. This theory always runs.
/// </summary>
/// <param name="conformance">The parser over the packs of the vendors, shared by the cases of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CuratedFixtureConformanceTests(ConformanceParser conformance) : IClassFixture<ConformanceParser>
{
	/// <summary>Gets the identifiers of the curated fixtures, one test case each.</summary>
	/// <returns>The identifiers in ordinal order.</returns>
	public static TheoryData<string> FixtureIds()
	{
		TheoryData<string> ids = [];
		foreach (ConformanceFixture fixture in FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory))
		{
			ids.Add(fixture.Id);
		}

		return ids;
	}

	/// <summary>The device output of a curated fixture, parsed by platform and command, gives exactly the expected records.</summary>
	/// <param name="fixtureId">The identifier of the fixture, <c>platform/command_directory/name</c>.</param>
	[Theory]
	[MemberData(nameof(FixtureIds))]
	public void TryParse_CuratedFixture_ReproducesTheExpectedRecords(string fixtureId)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fixtureId);
		ConformanceFixture fixture = ConformanceFixture.FromId(ConformanceLocations.CuratedFixturesDirectory, fixtureId);

		// Act
		string? failure = FixtureRunner.Run(conformance.Parser, fixture);

		// Assert
		if (failure is not null)
		{
			Assert.Fail(failure);
		}
	}

	/// <summary>The curated tree holds the 112 fixtures that the repository promises.</summary>
	[Fact]
	public void Enumerate_CuratedTree_HoldsOneHundredTwelveFixtures()
	{
		// Arrange & Act
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory);

		// Assert
		Assert.Equal(112, fixtures.Count);
	}

	/// <summary>
	/// Every curated fixture has an entry in the catalog of a vendor pack; the two RouterOS outputs of a device without PoE expect no record at all (which the contract reports as an empty parse) and the others expect at least one; five of them resolve through an entry with several
	/// templates (a set that joins its records), which is stated so that a change of the curated set is noticed.
	/// </summary>
	[Fact]
	public void Count_CuratedFixtures_EveryOneHasAnEntryAndOnlyTheNoPoeOnesExpectNoRecord()
	{
		// Arrange
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory);

		// Act
		FixtureGroupCounts counts = FixtureGroups.Count(conformance.Provider, fixtures);

		// Assert
		Assert.Equal(0, counts.WithoutEntry);
		Assert.Equal(2, counts.EmptyExpected);
		Assert.Equal(5, counts.MultiTemplate);
		Assert.Equal(0, counts.MultiTemplateAndEmptyExpected);
	}

	/// <summary>
	/// The run over the real templates of the vendor packs is not vacuous: a curated fixture whose first expected value is altered fails, and the message names the fixture, the
	/// record and the key.
	/// </summary>
	[Fact]
	public void Run_CuratedFixtureWithAlteredExpectation_FailsNamingTheFixtureTheRecordAndTheKey()
	{
		// Arrange
		ConformanceFixture original = FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory)
			.First(static fixture => Utf8Text.ReadAllText(fixture.ExpectedPath).Contains(": \"", StringComparison.Ordinal));
		using TemporaryDirectory directory = new();
		directory.WriteBytes(original.Id + ".raw", File.ReadAllBytes(original.RawPath));
		string yaml = Utf8Text.ReadAllText(original.ExpectedPath);
		int index = yaml.IndexOf(": \"", StringComparison.Ordinal);
		directory.WriteText(original.Id + ".yml", string.Concat(yaml.AsSpan(0, index + 3), "ZZ", yaml.AsSpan(index + 3)));
		ConformanceFixture altered = ConformanceFixture.FromId(directory.FullPath, original.Id);

		// Act
		string? failure = FixtureRunner.Run(conformance.Parser, altered);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith(original.Id + ": record 1 of ", failure, StringComparison.Ordinal);
		Assert.Contains(", key '", failure, StringComparison.Ordinal);
		Assert.Contains("ZZ", failure, StringComparison.Ordinal);
	}
}
