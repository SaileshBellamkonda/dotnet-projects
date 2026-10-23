// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="ContributedNames"/>, the name policy of the work that a package contributes to an engine. Each rule of the policy has an accepted vector and a refused vector, and a refused vector trips its own rule only, so a
/// message that names the wrong rule fails the test of the rule it should have named.
/// </summary>
/// <remarks>
/// The texts of the problems are pinned: they are fixed text that holds only the pack, the reserved word and the operation, never the value that failed its own grammar, so the tests also compare whole messages.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContributedNamesTests
{
	private const string PACK_SHAPE = "The pack must be letters and digits that start with a letter, at most 126 characters.";

	private const string SHAPE = "The name must have the form 'Acme/Segment', with segments of letters and digits that start with a letter, at most 128 characters in all.";

	private const string GENERIC_SHAPE = "The name must have the form 'Pack/Segment', with segments of letters and digits that start with a letter, at most 128 characters in all.";

	private const string NETTILLER_SEGMENT = "The name contains the segment 'NetTiller', which first-party names use. Rename the segment.";

	private const string VERSION = "The version must be V followed by a whole number without a leading zero, for example 'V1'.";

	private const string HOSTILE = "forged";

	/// <summary>Gets a name of the longest length: 128 characters, the pack and a slash included.</summary>
	/// <value>The name.</value>
	public static TheoryData<string> LongestName => ["Acme/" + new string('a', 123)];

	/// <summary>Gets a name of one character more than the longest length.</summary>
	/// <value>The name.</value>
	public static TheoryData<string> TooLongName => ["Acme/" + new string('a', 124)];

	private static string Reserved(string prefix) => $"The name starts with '{prefix}', which first-party steps, activities and workflows reserve. Start the name with the pack name of the package.";

	private static string PackReserved(string pack) => $"The pack '{pack}' is a name that first-party steps, activities and workflows reserve. Choose the pack name of the package.";

	/// <summary>
	/// Verifies the shape rule, accepted vectors: two or more segments of letters and digits that start with a letter, led by the pack and a slash, up to 128 characters.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Acme/Echo")]
	[InlineData("Acme/Group/Echo")]
	[InlineData("Acme/a1/B2")]
	[InlineData("Acme/E")]
	public void Validate_WithAWellShapedName_FindsNoProblem(string name)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme", name, "V1");

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies the shape rule, accepted vector at the limit: a name of 128 characters is well shaped.
	/// </summary>
	/// <param name="name">The name of 128 characters.</param>
	[Theory]
	[MemberData(nameof(LongestName))]
	public void Validate_WithANameOfTheLongestLength_FindsNoProblem(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme", name, "V1");

		// Assert
		Assert.Equal(128, name.Length);
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies the shape rule, refused vectors: one segment, an empty segment, a character outside letters and digits (including a letter or a digit of another script, at the head and in the tail of a segment), a segment that starts with a
	/// digit, a name too long, and a name that is not led by the pack, in the case of the pack, each refused with the one text of the rule.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Acme")]
	[InlineData("Acme/")]
	[InlineData("/Echo")]
	[InlineData("Acme//Echo")]
	[InlineData("Acme/Echo/")]
	[InlineData("Acme/Ec ho")]
	[InlineData("Acme/Ec.ho")]
	[InlineData("Acme/Ec-ho")]
	[InlineData("Acme/Ec_ho")]
	[InlineData("Acme/1Echo")]
	[InlineData("Acme/Écho")]
	[InlineData("Acme/EÉho")]
	[InlineData("Acme/E١")]
	[InlineData("Other/Echo")]
	[InlineData("acme/Echo")]
	[InlineData("")]
	public void Validate_WithAMalformedName_FindsTheShapeProblemOnly(string name)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme", name, "V1");

		// Assert
		Assert.Equal([SHAPE], problems);
	}

	/// <summary>
	/// Verifies the shape rule, refused vector past the limit: a name of 129 characters is refused.
	/// </summary>
	/// <param name="name">The name of 129 characters.</param>
	[Theory]
	[MemberData(nameof(TooLongName))]
	public void Validate_WithANameOfOneCharacterTooMany_FindsTheShapeProblemOnly(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme", name, "V1");

		// Assert
		Assert.Equal(129, name.Length);
		Assert.Equal([SHAPE], problems);
	}

	/// <summary>
	/// Verifies the pack rule, accepted vectors: letters and digits that start with a letter.
	/// </summary>
	/// <param name="pack">The pack.</param>
	[Theory]
	[InlineData("Acme")]
	[InlineData("ManagementState")]
	[InlineData("a")]
	[InlineData("Pack2")]
	public void Validate_WithAWellShapedPack_FindsNoProblem(string pack)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate(pack, pack + "/Echo", "V1");

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies the pack rule, refused vectors: a dot (the pack of a dotted project is written without its dots), a leading digit, a space, a slash or nothing, each refused with the one text of the rule and without the pack in it.
	/// </summary>
	/// <param name="pack">The pack.</param>
	[Theory]
	[InlineData("Acme.Tests")]
	[InlineData("1Acme")]
	[InlineData("Acme Pack")]
	[InlineData("Acme/Pack")]
	[InlineData("Acme-Pack")]
	[InlineData("")]
	public void Validate_WithAMalformedPack_FindsThePackProblemOnly(string pack)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate(pack, "Acme/Echo", "V1");

		// Assert
		Assert.Equal([PACK_SHAPE], problems);
	}

	/// <summary>
	/// Verifies the pack rule at the limit: a pack of 126 characters leads a name of 128, the longest, and is well shaped; a pack of 127 characters could not lead any name and is refused with the one text of the rule.
	/// </summary>
	[Fact]
	public void Validate_WithAPackOfTheLongestLength_FindsNoProblem_AndWithOneCharacterMore_FindsThePackProblemOnly()
	{
		// Arrange
		string longest = new('p', 126);
		string tooLong = new('p', 127);

		// Act
		IReadOnlyList<string> atTheLimit = ContributedNames.Validate(longest, longest + "/E", "V1");
		IReadOnlyList<string> pastTheLimit = ContributedNames.Validate(tooLong, "Acme/Echo", "V1");

		// Assert
		Assert.Empty(atTheLimit);
		Assert.Equal([PACK_SHAPE], pastTheLimit);
	}

	/// <summary>
	/// Verifies that a malformed pack and a name that is not led by it are two problems, and the name is told its form with a placeholder pack, since the pack cannot be trusted to be shown.
	/// </summary>
	[Fact]
	public void Validate_WithAMalformedPackAndAMalformedName_FindsBothProblems_AndShowsNeitherValue()
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Ac me", "Echo", "V1");

		// Assert
		Assert.Equal([PACK_SHAPE, GENERIC_SHAPE], problems);
	}

	/// <summary>
	/// Verifies the reserved rule, refused vectors: each of the first segments that first-party work reserves, in any case, is refused as a pack and as the first segment of a name, with the one text of the rule.
	/// </summary>
	/// <param name="pack">The reserved word, in the case given.</param>
	[Theory]
	[InlineData("NetTiller")]
	[InlineData("nettiller")]
	[InlineData("ITSM")]
	[InlineData("itsm")]
	[InlineData("ServiceNow")]
	[InlineData("SERVICENOW")]
	[InlineData("Workflow")]
	[InlineData("workflow")]
	[InlineData("Orchestration")]
	[InlineData("ORCHESTRATION")]
	[InlineData("Database")]
	[InlineData("database")]
	[InlineData("Email")]
	[InlineData("EMAIL")]
	[InlineData("DTFx")]
	[InlineData("dtfx")]
	public void Validate_WithAReservedPack_FindsTheReservedProblemOnly(string pack)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate(pack, pack + "/Echo", "V1");
		bool reserved = ContributedNames.IsReservedPack(pack);

		// Assert
		Assert.True(reserved);
		Assert.Equal([Reserved(pack)], problems);
	}

	/// <summary>
	/// Verifies that a reserved pack is refused on its own when the name is not led by it, with the problem of the pack and the problem of the form.
	/// </summary>
	[Fact]
	public void Validate_WithAReservedPackAndANameOfAnotherPack_FindsThePackProblemAndTheShapeProblem()
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Workflow", "Acme/Echo", "V1");

		// Assert
		Assert.Equal([PackReserved("Workflow"), "The name must have the form 'Workflow/Segment', with segments of letters and digits that start with a letter, at most 128 characters in all."], problems);
	}

	/// <summary>
	/// Verifies that a name that starts with a reserved first segment is refused for the segment, whoever the pack is, so that a pack cannot register a first-party prefix by listing it as the first segment of its names.
	/// </summary>
	[Fact]
	public void Validate_WithANameThatStartsWithAReservedSegment_FindsTheReservedProblem_AndTheShapeProblem()
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme", "Workflow/Echo", "V1");

		// Assert
		Assert.Equal([SHAPE, Reserved("Workflow")], problems);
	}

	/// <summary>
	/// Verifies the reserved rule, accepted vectors: a word that only contains a reserved word, or sounds like one, is not reserved, and neither is the empty text.
	/// </summary>
	/// <param name="pack">The pack.</param>
	[Theory]
	[InlineData("Acme")]
	[InlineData("Workflows")]
	[InlineData("Nettillers")]
	[InlineData("NetTillerLab")]
	[InlineData("EmailPlus")]
	[InlineData("Itsm2")]
	[InlineData("Databases")]
	[InlineData("")]
	public void IsReservedPack_WithAWordThatIsNotReserved_ReturnsFalse(string pack)
	{
		// Act
		bool reserved = ContributedNames.IsReservedPack(pack);

		// Assert
		Assert.False(reserved);
	}

	/// <summary>
	/// Verifies the segment rule, accepted vectors: a segment that only contains the word, or another word, is not the segment, and a segment of the word in a longer name is allowed.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Acme/Network/Echo")]
	[InlineData("Acme/NetTillers/Echo")]
	[InlineData("Acme/NetTillerLab")]
	[InlineData("Acme/Echo/Nettiller2")]
	public void Validate_WithANameWithoutTheNetTillerSegment_FindsNoProblem(string name)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme", name, "V1");

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies the segment rule, refused vectors: a segment that is the word, in any case and anywhere after the pack, is refused with the one text of the rule, which keeps a name from reproducing the keyed name of a first-party step.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Acme/NetTiller/Echo")]
	[InlineData("Acme/nettiller/Echo")]
	[InlineData("Acme/Echo/NETTILLER")]
	[InlineData("Acme/Net/nettiller")]
	public void Validate_WithANameThatHasTheNetTillerSegment_FindsTheSegmentProblemOnly(string name)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme", name, "V1");

		// Assert
		Assert.Equal([NETTILLER_SEGMENT], problems);
	}

	/// <summary>
	/// Verifies that the segment is refused in the name of a pack whose own name is that of an unkeyed first-party step segment, the case that a check of the first segment alone does not see.
	/// </summary>
	[Fact]
	public void Validate_WithAPackThatWouldReproduceAKeyedName_FindsTheSegmentProblemOnly()
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("lab", "lab/NetTiller/Command/Send", "V1");

		// Assert
		Assert.Equal([NETTILLER_SEGMENT], problems);
	}

	/// <summary>
	/// Verifies the version rule, accepted vectors: the letter V and a whole number without a leading zero.
	/// </summary>
	/// <param name="version">The version.</param>
	[Theory]
	[InlineData("V1")]
	[InlineData("V2")]
	[InlineData("V10")]
	[InlineData("V123456")]
	public void Validate_WithAWellFormedVersion_FindsNoProblem(string version)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme", "Acme/Echo", version);

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies the version rule, refused vectors: a lower-case letter, zero, a leading zero, no letter, no number, a dot, a trailing letter, a sign, a space, nothing, a digit of another script (as the whole number and after a digit) and a doubled letter, each
	/// refused with the one text of the rule and without the version in it.
	/// </summary>
	/// <param name="version">The version.</param>
	[Theory]
	[InlineData("v1")]
	[InlineData("V0")]
	[InlineData("V01")]
	[InlineData("1")]
	[InlineData("V")]
	[InlineData("V1.0")]
	[InlineData("V1a")]
	[InlineData("V-1")]
	[InlineData(" V1")]
	[InlineData("V1 ")]
	[InlineData("")]
	[InlineData("V١")]
	[InlineData("V1١")]
	[InlineData("VV1")]
	public void Validate_WithAMalformedVersion_FindsTheVersionProblemOnly(string version)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme", "Acme/Echo", version);

		// Assert
		Assert.Equal([VERSION], problems);
	}

	/// <summary>
	/// Verifies that the problems of the pack, the name and the version are all reported, in that order, so that an author sees everything that is wrong in one run.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblems_ReportsThemInTheOrderOfThePackTheNameAndTheVersion()
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate("Acme.Tests", "Acme/Echo/NetTiller", "1");

		// Assert
		Assert.Equal([PACK_SHAPE, NETTILLER_SEGMENT, VERSION], problems);
	}

	/// <summary>
	/// Verifies that the problems are fixed text: a value that is not part of the grammar (a line break, a control character, a text that is far too long) is never repeated, so that nothing that did not come from the author's own constants
	/// can reach a log or an exception.
	/// </summary>
	[Fact]
	public void Validate_WithValuesThatCarryAForgedLine_NeverRepeatsThem()
	{
		// Arrange
		string pack = "Acme\u0000" + HOSTILE;
		string name = "Acme/Echo\r\n" + HOSTILE + new string('x', 5000);
		string version = "V1\r\n" + HOSTILE;

		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate(pack, name, version);

		// Assert
		Assert.Equal(3, problems.Count);
		Assert.All(problems, static problem => Assert.DoesNotContain(HOSTILE, problem, StringComparison.Ordinal));
		Assert.All(problems, static problem => Assert.All(problem, static character => Assert.True(character is >= ' ' and <= '~')));
		Assert.All(problems, static problem => Assert.True(problem.Length < 200));
	}

	/// <summary>
	/// Verifies that the policy refuses a missing pack, name or version as a missing argument.
	/// </summary>
	[Fact]
	public void Validate_WithAMissingArgument_ThrowsArgumentNullException()
	{
		// Act and Assert
		Assert.Equal("pack", Assert.Throws<ArgumentNullException>(static () => ContributedNames.Validate(null!, "Acme/Echo", "V1")).ParamName);
		Assert.Equal("name", Assert.Throws<ArgumentNullException>(static () => ContributedNames.Validate("Acme", null!, "V1")).ParamName);
		Assert.Equal("version", Assert.Throws<ArgumentNullException>(static () => ContributedNames.Validate("Acme", "Acme/Echo", null!)).ParamName);
		Assert.Equal("pack", Assert.Throws<ArgumentNullException>(static () => ContributedNames.IsReservedPack(null!)).ParamName);
	}

	/// <summary>
	/// Verifies that a step and an activity are registered under the service key and a slash when the domain has a key, and under the name alone when it has none or a blank one, as both engines do.
	/// </summary>
	/// <param name="serviceKey">The service key.</param>
	/// <param name="expected">The name the engine registers.</param>
	[Theory]
	[InlineData(null, "Acme/Echo")]
	[InlineData("", "Acme/Echo")]
	[InlineData("  ", "Acme/Echo")]
	[InlineData("lab", "lab/Acme/Echo")]
	[InlineData("prod-eu", "prod-eu/Acme/Echo")]
	public void FinalName_PutsTheServiceKeyInFrontOfTheName_WhenTheDomainHasOne(string? serviceKey, string expected)
	{
		// Act
		string name = ContributedNames.FinalName(serviceKey, "Acme/Echo");

		// Assert
		Assert.Equal(expected, name);
	}

	/// <summary>
	/// Verifies that the final name of a missing name is refused as a missing argument.
	/// </summary>
	[Fact]
	public void FinalName_WithAMissingName_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => ContributedNames.FinalName("lab", null!));

		// Assert
		Assert.Equal("name", exception.ParamName);
	}

	/// <summary>
	/// Verifies the operation rule, accepted vectors: the name in lower case with each slash turned into a dot, which is the operation that the instruments and the spans of a step are named after.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <param name="expected">The operation.</param>
	[Theory]
	[InlineData("Sample/Echo", "sample.echo")]
	[InlineData("Acme/Group/Echo", "acme.group.echo")]
	[InlineData("Acme/Echo2", "acme.echo2")]
	[InlineData("sample/echo", "sample.echo")]
	public void OperationFor_WithAWellShapedName_IsTheNameInLowerCaseWithDots(string name, string expected)
	{
		// Act
		string operation = ContributedNames.OperationFor(name);

		// Assert
		Assert.Equal(expected, operation);
	}

	/// <summary>
	/// Verifies the operation rule, refused vectors: a name that is not well shaped has no operation, so that request data can never create an instrument; the refusal is fixed text that does not repeat the name.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Sample")]
	[InlineData("Sample/")]
	[InlineData("Sample/Ec ho")]
	[InlineData("Sample/Ec.ho")]
	[InlineData("Sample/1Echo")]
	[InlineData("Sample/Echo\nforged")]
	[InlineData("")]
	public void OperationFor_WithAMalformedName_ThrowsArgumentException(string name)
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ContributedNames.OperationFor(name));

		// Assert
		Assert.Equal("name", exception.ParamName);
		Assert.StartsWith(GENERIC_SHAPE, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("forged", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an operation of a name that is too long, or missing, is refused.
	/// </summary>
	[Fact]
	public void OperationFor_WithANameThatIsTooLongOrMissing_IsRefused()
	{
		// Arrange
		string tooLong = "Acme/" + new string('a', 124);

		// Act and Assert
		Assert.Equal("name", Assert.Throws<ArgumentException>(() => ContributedNames.OperationFor(tooLong)).ParamName);
		Assert.Equal("name", Assert.Throws<ArgumentNullException>(static () => ContributedNames.OperationFor(null!)).ParamName);
	}

	/// <summary>
	/// Verifies that the reserved rule and the operation rule are as strict on the longest name as on a short one: a name of 128 characters has an operation of 128 characters.
	/// </summary>
	[Fact]
	public void OperationFor_WithTheLongestName_KeepsItsLength()
	{
		// Arrange
		string name = "Acme/" + new string('a', 123);

		// Act
		string operation = ContributedNames.OperationFor(name);

		// Assert
		Assert.Equal(128, operation.Length);
		Assert.Equal("acme." + new string('a', 123), operation);
	}
}
