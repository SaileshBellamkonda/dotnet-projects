// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Sorts the fixtures of a tree into the groups that the contract treats in its own way, so that a test can say how many fall into each.
/// </summary>
internal static class FixtureGroups
{
	/// <summary>Counts the fixtures of each group.</summary>
	/// <param name="provider">The provider whose catalog says which entry a fixture resolves to.</param>
	/// <param name="fixtures">The fixtures.</param>
	/// <returns>The counts.</returns>
	/// <exception cref="InvalidDataException">The expected records of a fixture do not have the expected shape.</exception>
	internal static FixtureGroupCounts Count(ITextExtractTemplateProvider provider, IReadOnlyList<ConformanceFixture> fixtures)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(fixtures);

		int withoutEntry = 0;
		int multiTemplate = 0;
		int emptyExpected = 0;
		int both = 0;
		foreach (ConformanceFixture fixture in fixtures)
		{
			LibraryLookup? lookup = provider.Find(fixture.Platform, fixture.Command);
			bool isMulti = lookup is not null && lookup.Entry.TemplateNames.Count > 1;
			bool isEmpty = ExpectedRecordsReader.Read(Utf8Text.ReadAllText(fixture.ExpectedPath)).Count == 0;
			withoutEntry += lookup is null ? 1 : 0;
			multiTemplate += isMulti ? 1 : 0;
			emptyExpected += isEmpty ? 1 : 0;
			both += isMulti && isEmpty ? 1 : 0;
		}

		return new FixtureGroupCounts(fixtures.Count, withoutEntry, multiTemplate, emptyExpected, both);
	}
}
