// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="PlatformDescriptor.AcceptedLogins"/>: the default, the copy made when the list is assigned, and the rules <see cref="PlatformDescriptor.Validate"/> holds it to (a list that is not empty, whose
/// styles are defined, other than <see cref="TransportLoginStyle.Unspecified"/>, and distinct). The expected messages are literals of this class, not the text the descriptor holds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformDescriptorAcceptedLoginsTests
{
	private const string MEMBER = "AcceptedLogins";

	private const string EMPTY_MESSAGE = "At least one login style is required.";

	private const string DUPLICATE_MESSAGE = "A login style is listed twice.";

	private const string UNDEFINED_MESSAGE = "A login style must be TransportAuthenticated or InBandDialog.";

	private static readonly Dictionary<string, TransportLoginStyle[]> _lists = new(StringComparer.Ordinal)
	{
		["authenticated-twice"] = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.TransportAuthenticated],
		["dialog-twice"] = [TransportLoginStyle.InBandDialog, TransportLoginStyle.InBandDialog],
		["authenticated-again-last"] = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog, TransportLoginStyle.TransportAuthenticated],
		["dialog-again-last"] = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog, TransportLoginStyle.InBandDialog],
		["unspecified-first"] = [TransportLoginStyle.Unspecified, TransportLoginStyle.InBandDialog],
		["unspecified-last"] = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.Unspecified],
		["unspecified-alone"] = [TransportLoginStyle.Unspecified],
		["default-alone"] = [default],
		["three-last"] = [TransportLoginStyle.TransportAuthenticated, (TransportLoginStyle)3],
		["ninety-nine-first"] = [(TransportLoginStyle)99, TransportLoginStyle.InBandDialog],
		["minus-one-alone"] = [(TransportLoginStyle)(-1)],
		["largest-last"] = [TransportLoginStyle.InBandDialog, (TransportLoginStyle)int.MaxValue],
	};

	/// <summary>
	/// Verifies that a descriptor that says nothing about its login styles accepts the style of a transport that authenticates while it connects, and nothing else, and is valid.
	/// </summary>
	[Fact]
	public void AcceptedLogins_OfADescriptorWithOnlyAName_IsTransportAuthenticatedOnly()
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os" };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], descriptor.AcceptedLogins);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that every list of defined, distinct styles is valid, whatever the order and whichever style is listed.
	/// </summary>
	/// <param name="first">The style at the first position.</param>
	/// <param name="second">The style at the second position, or <see cref="TransportLoginStyle.Unspecified"/> for a list of one.</param>
	[Theory]
	[InlineData(TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.Unspecified)]
	[InlineData(TransportLoginStyle.InBandDialog, TransportLoginStyle.Unspecified)]
	[InlineData(TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog)]
	[InlineData(TransportLoginStyle.InBandDialog, TransportLoginStyle.TransportAuthenticated)]
	public void Validate_WithDefinedDistinctStyles_ReturnsNoViolations(TransportLoginStyle first, TransportLoginStyle second)
	{
		// Arrange
		TransportLoginStyle[] styles = second == TransportLoginStyle.Unspecified ? [first] : [first, second];
		PlatformDescriptor descriptor = new() { Name = "acme_os", AcceptedLogins = styles };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal(styles, descriptor.AcceptedLogins);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that an empty list is reported once, at the member.
	/// </summary>
	[Fact]
	public void Validate_WithAnEmptyList_ReportsTheMember()
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os", AcceptedLogins = [] };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal([new PlatformViolation(MEMBER, EMPTY_MESSAGE)], violations);
	}

	/// <summary>
	/// Verifies that a list that is assigned as <see langword="null"/> becomes an empty one, as every other list of the descriptor does, and is reported as empty rather than thrown on.
	/// </summary>
	[Fact]
	public void Validate_WithANullList_ReportsTheMemberAsEmpty()
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os", AcceptedLogins = null! };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(descriptor.AcceptedLogins);
		Assert.Equal([new PlatformViolation(MEMBER, EMPTY_MESSAGE)], violations);
	}

	/// <summary>
	/// Verifies that a style that is listed again is reported at the position of the later one, once, and the first occurrence is not.
	/// </summary>
	/// <param name="list">The name of the list in the table of the class.</param>
	/// <param name="path">The member and position that carry the violation.</param>
	[Theory]
	[InlineData("authenticated-twice", "AcceptedLogins[1]")]
	[InlineData("dialog-twice", "AcceptedLogins[1]")]
	[InlineData("authenticated-again-last", "AcceptedLogins[2]")]
	[InlineData("dialog-again-last", "AcceptedLogins[2]")]
	public void Validate_WithAStyleListedTwice_ReportsTheLaterPosition(string list, string path)
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os", AcceptedLogins = _lists[list] };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal([new PlatformViolation(path, DUPLICATE_MESSAGE)], violations);
	}

	/// <summary>
	/// Verifies that <see cref="TransportLoginStyle.Unspecified"/> (also the value of <see langword="default"/>) and a number that is not a member of the enumeration are reported at their position, with a text that does not
	/// quote the number.
	/// </summary>
	/// <param name="list">The name of the list in the table of the class.</param>
	/// <param name="path">The member and position that carry the violation.</param>
	[Theory]
	[InlineData("unspecified-first", "AcceptedLogins[0]")]
	[InlineData("unspecified-last", "AcceptedLogins[1]")]
	[InlineData("unspecified-alone", "AcceptedLogins[0]")]
	[InlineData("default-alone", "AcceptedLogins[0]")]
	[InlineData("three-last", "AcceptedLogins[1]")]
	[InlineData("ninety-nine-first", "AcceptedLogins[0]")]
	[InlineData("minus-one-alone", "AcceptedLogins[0]")]
	[InlineData("largest-last", "AcceptedLogins[1]")]
	public void Validate_WithAStyleThatIsNotALoginStyle_ReportsThatPosition(string list, string path)
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os", AcceptedLogins = _lists[list] };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal([new PlatformViolation(path, UNDEFINED_MESSAGE)], violations);
	}

	/// <summary>
	/// Verifies that a style that is not a login style is reported where it stands each time, and is never taken for a duplicate of itself: only a style that is valid can be listed twice.
	/// </summary>
	/// <param name="first">The style at the first position.</param>
	/// <param name="second">The style at the second position.</param>
	[Theory]
	[InlineData(TransportLoginStyle.Unspecified, TransportLoginStyle.Unspecified)]
	[InlineData((TransportLoginStyle)99, (TransportLoginStyle)99)]
	[InlineData((TransportLoginStyle)(-1), TransportLoginStyle.Unspecified)]
	public void Validate_WithTheSameStyleThatIsNotALoginStyleTwice_ReportsEachPositionAsNotALoginStyle(TransportLoginStyle first, TransportLoginStyle second)
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os", AcceptedLogins = [first, second] };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal([new PlatformViolation("AcceptedLogins[0]", UNDEFINED_MESSAGE), new PlatformViolation("AcceptedLogins[1]", UNDEFINED_MESSAGE)], violations);
	}

	/// <summary>
	/// Verifies that every problem of one list is reported in one call, in the order of the positions.
	/// </summary>
	[Fact]
	public void Validate_WithADuplicateAndTwoStylesThatAreNotLoginStyles_ReportsAllOfThemInOrder()
	{
		// Arrange
		PlatformDescriptor descriptor = new()
		{
			Name = "acme_os",
			AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.Unspecified, (TransportLoginStyle)99],
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal(
			[
				new PlatformViolation("AcceptedLogins[1]", DUPLICATE_MESSAGE),
				new PlatformViolation("AcceptedLogins[2]", UNDEFINED_MESSAGE),
				new PlatformViolation("AcceptedLogins[3]", UNDEFINED_MESSAGE),
			],
			violations);
	}

	/// <summary>
	/// Verifies that every problem of a descriptor with a fault in each of the parts that surround the login styles is reported in the order of the members, and in full: the names, the login styles, the members
	/// of the dialog login, and last the agreement of the dialog login with the login styles.
	/// </summary>
	[Fact]
	public void Validate_WithAFaultInEachPartAroundTheLoginStyles_ReportsEveryProblemInTheOrderOfTheMembers()
	{
		// Arrange
		PlatformDescriptor descriptor = new()
		{
			Name = "Bad Name",
			AcceptedLogins = [TransportLoginStyle.Unspecified],
			DialogLogin = new DialogLoginSpec { UserNameTerminator = "x" },
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal(
			[
				new PlatformViolation("Name", "A device type is lower case: letters, digits, and underscores, starting with a letter."),
				new PlatformViolation("AcceptedLogins[0]", UNDEFINED_MESSAGE),
				new PlatformViolation("DialogLogin.UserNameTerminator", "A line end is one or more carriage returns and line feeds."),
				new PlatformViolation("DialogLogin", "A login dialog needs the in-band dialog login style."),
			],
			violations);
	}

	/// <summary>
	/// Verifies that a list assigned to the member is copied, so the creator cannot change a descriptor through the list it kept.
	/// </summary>
	[Fact]
	public void AcceptedLogins_AssignedFromAList_IsCopied()
	{
		// Arrange
		List<TransportLoginStyle> styles = [TransportLoginStyle.TransportAuthenticated];

		// Act
		PlatformDescriptor descriptor = new() { Name = "acme_os", AcceptedLogins = styles };
		styles.Add(TransportLoginStyle.InBandDialog);
		styles.Clear();

		// Assert
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], descriptor.AcceptedLogins);
		Assert.Empty(descriptor.Validate());
	}

	/// <summary>
	/// Verifies that a <see langword="with"/> expression replaces the list in the copy and leaves the descriptor it was made from as it was.
	/// </summary>
	[Fact]
	public void With_OnAcceptedLogins_LeavesTheOriginalUnchanged()
	{
		// Arrange
		PlatformDescriptor original = new() { Name = "acme_os" };

		// Act
		PlatformDescriptor both = original with { AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog] };

		// Assert
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], original.AcceptedLogins);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], both.AcceptedLogins);
		Assert.Empty(original.Validate());
		Assert.Empty(both.Validate());
	}
}
