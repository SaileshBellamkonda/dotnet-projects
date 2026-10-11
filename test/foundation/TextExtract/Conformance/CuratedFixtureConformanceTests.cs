// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Gate (a) of section 11.2 of the TextExtract internals specification over the curated fixtures that the repository keeps (112 of the 1,168 of the listed platforms): every recorded device output
/// reproduces its expected records through the engine, with the templates of the converted bundle resolved through its catalog.
/// One case per fixture; the case is named by <c>platform/command_directory/name</c>. This theory always runs.
/// </summary>
/// <param name="bundle">The converted bundle, shared by the cases of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CuratedFixtureConformanceTests(ConformanceBundle bundle) : IClassFixture<ConformanceBundle>
{
	/// <summary>Gets the identifiers of the curated fixtures, one test case each.</summary>
	/// <returns>The identifiers in ordinal order.</returns>
	public static TheoryData<string> FixtureIds()
	{
		TheoryData<string> ids = new();
		foreach (ConformanceFixture fixture in FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory))
		{
			ids.Add(fixture.Id);
		}

		return ids;
	}

	/// <summary>The device output of a curated fixture, run through the template set of its catalog entry, gives exactly the expected records.</summary>
	/// <param name="fixtureId">The identifier of the fixture, <c>platform/command_directory/name</c>.</param>
	[Theory]
	[MemberData(nameof(FixtureIds))]
	public void Extract_CuratedFixture_ReproducesTheExpectedRecords(string fixtureId)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fixtureId);
		ConformanceFixture fixture = ConformanceFixture.FromId(ConformanceLocations.CuratedFixturesDirectory, fixtureId);

		// Act
		string? failure = FixtureRunner.Run(bundle.LibraryFor(fixture), fixture, TestContext.Current.CancellationToken);

		// Assert
		if (failure is not null)
		{
			Assert.Fail(failure);
		}
	}

	/// <summary>
	/// The run over the real bundle is not vacuous: a curated fixture whose first expected value is altered fails, and the message names
	/// the fixture, the record and the key.
	/// </summary>
	[Fact]
	public void Extract_CuratedFixtureWithAlteredExpectation_FailsNamingTheFixtureTheRecordAndTheKey()
	{
		// Arrange
		ConformanceFixture original = FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory)
			.First(static fixture => Utf8Text.ReadAllText(fixture.ExpectedPath).Contains(": \"", StringComparison.Ordinal));
		using TemporaryDirectory directory = new();
		string relative = original.Platform + "/" + original.CommandDirectory + "/" + original.Name;
		directory.WriteBytes(relative + ".raw", File.ReadAllBytes(original.RawPath));
		string yaml = Utf8Text.ReadAllText(original.ExpectedPath);
		int index = yaml.IndexOf(": \"", StringComparison.Ordinal);
		directory.WriteText(relative + ".yml", string.Concat(yaml.AsSpan(0, index + 3), "ZZ", yaml.AsSpan(index + 3)));
		ConformanceFixture altered = ConformanceFixture.FromId(directory.FullPath, original.Id);

		// Act
		string? failure = FixtureRunner.Run(bundle.LibraryFor(altered), altered, TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith(original.Id + ": record 1 of ", failure, StringComparison.Ordinal);
		Assert.Contains(", key '", failure, StringComparison.Ordinal);
		Assert.Contains("ZZ", failure, StringComparison.Ordinal);
	}
}
