// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Checks how the platform file is read for the conformance run: a name per line, a comment that runs to the end of the line, the marker <c>no-templates</c> after a name, and blank lines.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConformancePlatformsTests
{
	/// <summary>Names, comments, blank lines, the marker and CRLF line ends give the set of the names.</summary>
	[Fact]
	public void Names_LinesWithCommentsMarkersAndBlanks_YieldTheNames()
	{
		// Arrange
		string[] lines =
		[
			"# the platforms",
			string.Empty,
			"cisco_ios",
			"linux\r",
			"frr no-templates   # no templates on purpose",
			"   cisco_xr   # indented",
		];

		// Act
		HashSet<string> names = ConformancePlatforms.Names(lines);

		// Assert
		Assert.Equal(["cisco_ios", "cisco_xr", "frr", "linux"], names.Order(StringComparer.Ordinal).ToArray());
	}

	/// <summary>A word after the name that is not the marker, and a third word, are refused.</summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("cisco_ios extra")]
	[InlineData("frr no-templates extra")]
	public void Names_LineWithAnUnknownWord_Throws(string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);

		// Act & Assert
		Assert.Throws<InvalidDataException>(() => ConformancePlatforms.Names(["cisco_ios", line]));
	}

	/// <summary>A file without a name is refused, so a misspelled path cannot pass for an empty list.</summary>
	[Fact]
	public void Names_NoPlatform_Throws()
	{
		// Arrange & Act & Assert
		Assert.Throws<InvalidDataException>(() => ConformancePlatforms.Names(["# only a comment", string.Empty]));
	}

	/// <summary>The names of several platform files are one set, so a vendor folder's platforms add to those of the shared platform file of the template engine, and the baked value of the files is split like the baked value of the folders.</summary>
	[Fact]
	public void NamesOfFiles_OverTwoFiles_IsTheUnionOfTheirNames()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		directory.WriteText("shared.txt", "cisco_ios\nlinux no-templates # a comment\n");
		directory.WriteText("vendor.txt", "# only the vendor\nmikrotik_routeros\nlinux\n");

		// Act
		HashSet<string> names = ConformancePlatforms.NamesOfFiles([Path.Combine(directory.FullPath, "shared.txt"), Path.Combine(directory.FullPath, "vendor.txt")]);
		IReadOnlyList<string> split = ConformanceLocations.SplitFiles(" /one/a.txt ;/two/b.txt;; ");

		// Assert
		Assert.Equal(["cisco_ios", "linux", "mikrotik_routeros"], names.Order(StringComparer.Ordinal));
		Assert.Equal(["/one/a.txt", "/two/b.txt"], split);
		Assert.Throws<InvalidOperationException>(static () => ConformanceLocations.SplitFiles(" ; "));
	}

	/// <summary>The platform file of the repository lists the platform folders of the curated fixtures.</summary>
	[Fact]
	public void Names_PlatformFileOfTheRepository_ListsTheFoldersOfTheCuratedFixtures()
	{
		// Arrange
		HashSet<string> names = ConformancePlatforms.Names();

		// Act
		string[] folders = [.. FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory).Select(static fixture => fixture.Platform).Distinct(StringComparer.Ordinal)];

		// Assert
		Assert.All(folders, folder => Assert.Contains(folder, names));
	}
}
