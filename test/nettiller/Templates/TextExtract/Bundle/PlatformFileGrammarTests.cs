// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Bundle;

/// <summary>
/// Pins the grammar of the platform file as <see cref="BundlePlatformFile"/> reads it: comments, blank lines, white space, the marker, duplicates, case and an empty file. The aggregate tests of the umbrella package read the same
/// format with a reader of their own, because a test project does not link sources of another one, and pin the same rows, so a difference between the two readers fails one of the two projects.
/// </summary>
/// <remarks>
/// Both readers are more lenient than the converter that reads the platform file when it refreshes the bundle: the converter refuses a name that is not made of lower-case letters, digits and underscores, a platform that is listed twice
/// and a file that lists no platform, and it skips a byte-order mark. The test readers accept all of these: a wrong name or a missing platform fails the comparison with the platforms of the drivers, and a platform listed twice fails
/// the check that every platform is listed once, so the test readers need not decide twice.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformFileGrammarTests
{
	// The grammar of the platform file, one row for each case, with the result that both readers give: the names in order, a trailing ! for a name that carries the marker no-templates, or REJECT for a file that is refused.
	// The same rows are in VendorPlatformFileTests in the aggregate tests of the umbrella package, which run them through the reader that this project does not share; a change in one reader that is not made in the other fails there.
	private static readonly GrammarRow[] _grammar =
	[
		new("EmptyFile", [], string.Empty),
		new("OnlyBlankAndCommentLines", [string.Empty, "   ", "# a", "\t# b"], string.Empty),
		new("OneName", ["acme_os"], "acme_os"),
		new("MarkedName", ["acme_os no-templates"], "acme_os!"),
		new("MarkerInUpperCase", ["acme_os NO-TEMPLATES"], "REJECT"),
		new("MarkerInMixedCase", ["acme_os No-Templates"], "REJECT"),
		new("WhiteSpaceAroundTheWords", ["  acme_os\t no-templates  "], "acme_os!"),
		new("CarriageReturnAtTheEnd", ["acme_os\r"], "acme_os"),
		new("CommentAfterTheName", ["acme_os # note"], "acme_os"),
		new("MarkerInsideAComment", ["acme_os # no-templates"], "acme_os"),
		new("CommentFromTheFirstColumn", ["#acme_os"], string.Empty),
		new("DuplicateNames", ["acme_os", "acme_os"], "acme_os,acme_os"),
		new("SameNameMarkedAndUnmarked", ["acme_os", "acme_os no-templates"], "acme_os,acme_os!"),
		new("UpperCaseNameKept", ["ACME_OS"], "ACME_OS"),
		new("OddCharactersInTheNameKept", ["acme-os.1"], "acme-os.1"),
		new("UnknownSecondWord", ["acme_os extra"], "REJECT"),
		new("ThirdWord", ["acme_os no-templates extra"], "REJECT"),
		new("OrderKept", ["zeta_os", "acme_os no-templates", "mid_os"], "zeta_os,acme_os!,mid_os"),
	];

	private sealed record GrammarRow(string Name, string[] Lines, string Expected);

	/// <summary>Gets the names of the grammar rows as theory data.</summary>
	public static TheoryData<string> GrammarRowNames => new(_grammar.Select(static row => row.Name));

	/// <summary>Verifies that the reader gives the result of a row of the grammar table: the names and markers in order, or a refusal.</summary>
	/// <param name="rowName">The name of the row.</param>
	[Theory]
	[MemberData(nameof(GrammarRowNames))]
	public void Parse_GivesTheResultOfTheGrammarRow(string rowName)
	{
		// Arrange
		GrammarRow row = Assert.Single(_grammar, candidate => string.Equals(candidate.Name, rowName, StringComparison.Ordinal));

		// Act
		string result;
		try
		{
			result = string.Join(',', BundlePlatformFile.Parse(row.Lines).Select(static platform => platform.Name + (platform.NoTemplates ? "!" : string.Empty)));
		}
		catch (Xunit.Sdk.XunitException)
		{
			result = "REJECT";
		}

		// Assert
		Assert.Equal(row.Expected, result);
	}
}
