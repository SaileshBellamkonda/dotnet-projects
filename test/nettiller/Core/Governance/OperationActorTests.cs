// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="OperationActor"/>: the identity and the roles that a caller asserts, and the bounds that keep the one caller-supplied text of an audit event free of free text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OperationActorTests
{
	/// <summary>Gets identities that the rules refuse.</summary>
	/// <value>The identities.</value>
	public static TheoryData<string> InvalidTexts =>
	[
		string.Empty,
		" ",
		" alice",
		"alice ",
		"\talice",
		"alice\n",
		"ali\nce",
		"ali\rce",
		"ali\tce",
		"ali\0ce",
		"ali\u007fce",
		"ali\u0085ce",
		"ali\u2028ce",
		"ali\u2029ce",
		"ali\u200bce",
		"ali\u200dce",
		"ali\u202ece",
		"ali\u2066ce",
		"ali\u00adce",
		"ali\ufeffce",
		"\u202ealice",
		"ali\ue000ce",
	];

	/// <summary>Gets texts with a surrogate that has no partner, which are not text at all.</summary>
	/// <value>The texts.</value>
	private static string[] UnpairedSurrogates { get; } = ["ali\ud800ce", "ali\udc00ce", "alice\ud83d", "\ude00alice", "ali\ude00\ud83dce"];

	/// <summary>
	/// Verifies that an actor reports the identity and the roles it was created with, in order.
	/// </summary>
	[Fact]
	public void Constructor_KeepsTheIdentityAndTheRolesInOrder()
	{
		// Act
		OperationActor actor = new("alice", ["operator", "auditor"]);

		// Assert
		Assert.Equal("alice", actor.Id);
		Assert.Equal(["operator", "auditor"], actor.Roles);
	}

	/// <summary>
	/// Verifies that an actor with no roles has an empty list, whether the caller passed nothing or <see langword="null"/>.
	/// </summary>
	[Fact]
	public void Constructor_WithoutRoles_HasNone()
	{
		// Act
		OperationActor omitted = new("alice");
		OperationActor none = new("alice", null);

		// Assert
		Assert.Empty(omitted.Roles);
		Assert.Empty(none.Roles);
	}

	/// <summary>
	/// Verifies that the roles are copied when the actor is created, so a later change to the sequence that was passed does not change the actor, and that the list the actor hands out cannot be changed through a cast.
	/// </summary>
	[Fact]
	public void Constructor_CopiesTheRoles_AndTheListIsReadOnly()
	{
		// Arrange
		List<string> roles = ["operator"];

		// Act
		OperationActor actor = new("alice", roles);
		roles.Add("admin");

		// Assert
		Assert.Equal(["operator"], actor.Roles);
		Assert.True(((ICollection<string>)actor.Roles).IsReadOnly);
	}

	/// <summary>
	/// Verifies that the longest identity and the longest role are accepted, and that a space inside the text is allowed.
	/// </summary>
	[Fact]
	public void Constructor_AcceptsTheLongestTexts_AndSpacesInside()
	{
		// Arrange
		string longestId = new('a', OperationActor.MAX_ID_LENGTH);
		string longestRole = new('r', OperationActor.MAX_ROLE_LENGTH);

		// Act
		OperationActor actor = new(longestId, [longestRole, "network operator"]);

		// Assert
		Assert.Equal(longestId, actor.Id);
		Assert.Equal([longestRole, "network operator"], actor.Roles);
	}

	/// <summary>
	/// Verifies that the largest number of roles is accepted.
	/// </summary>
	[Fact]
	public void Constructor_AcceptsTheLargestNumberOfRoles()
	{
		// Arrange
		string[] roles = [.. Enumerable.Range(0, OperationActor.MAX_ROLES).Select(static index => $"role{index}")];

		// Act
		OperationActor actor = new("alice", roles);

		// Assert
		Assert.Equal(roles, actor.Roles);
	}

	/// <summary>
	/// Verifies that a missing identity is refused as null.
	/// </summary>
	[Fact]
	public void Constructor_WithANullIdentity_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new OperationActor(null!));
	}

	/// <summary>
	/// Verifies that an identity the rules refuse is refused with the fixed message and the name of the parameter, and that the message does not repeat the identity.
	/// </summary>
	/// <param name="id">The identity.</param>
	[Theory]
	[MemberData(nameof(InvalidTexts))]
	public void Constructor_WithAnInvalidIdentity_ThrowsTheFixedMessage(string id)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(id);

		// Act
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => new OperationActor(id));

		// Assert
		Assert.StartsWith(OperationActor.INVALID_ID_MESSAGE, refusal.Message, StringComparison.Ordinal);
		Assert.Equal("id", refusal.ParamName);
		Assert.Null(refusal.InnerException);
		if (id.Trim().Length > 0)
		{
			Assert.DoesNotContain(id, refusal.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that an identity that is one character too long is refused, and that the message does not repeat it.
	/// </summary>
	[Fact]
	public void Constructor_WithAnIdentityOneCharacterTooLong_Throws()
	{
		// Arrange
		string id = new('a', OperationActor.MAX_ID_LENGTH + 1);

		// Act
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => new OperationActor(id));

		// Assert
		Assert.StartsWith(OperationActor.INVALID_ID_MESSAGE, refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(id, refusal.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a role the rules refuse is refused with the fixed message and the name of the parameter, and that the message does not repeat the role.
	/// </summary>
	/// <param name="role">The role.</param>
	[Theory]
	[MemberData(nameof(InvalidTexts))]
	public void Constructor_WithAnInvalidRole_ThrowsTheFixedMessage(string role)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(role);

		// Act
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => new OperationActor("alice", ["operator", role]));

		// Assert
		Assert.StartsWith(OperationActor.INVALID_ROLE_MESSAGE, refusal.Message, StringComparison.Ordinal);
		Assert.Equal("roles", refusal.ParamName);
		Assert.Null(refusal.InnerException);
		if (role.Trim().Length > 0)
		{
			Assert.DoesNotContain(role, refusal.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a null role and a role that is one character too long are refused.
	/// </summary>
	[Fact]
	public void Constructor_WithANullOrTooLongRole_Throws()
	{
		// Arrange
		string longRole = new('r', OperationActor.MAX_ROLE_LENGTH + 1);

		// Act
		ArgumentException nullRole = Assert.Throws<ArgumentException>(static () => new OperationActor("alice", ["operator", null!]));
		ArgumentException tooLong = Assert.Throws<ArgumentException>(() => new OperationActor("alice", [longRole]));

		// Assert
		Assert.StartsWith(OperationActor.INVALID_ROLE_MESSAGE, nullRole.Message, StringComparison.Ordinal);
		Assert.StartsWith(OperationActor.INVALID_ROLE_MESSAGE, tooLong.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(longRole, tooLong.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that more roles than allowed are refused.
	/// </summary>
	[Fact]
	public void Constructor_WithTooManyRoles_Throws()
	{
		// Arrange
		string[] roles = [.. Enumerable.Range(0, OperationActor.MAX_ROLES + 1).Select(static index => $"role{index}")];

		// Act
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => new OperationActor("alice", roles));

		// Assert
		Assert.StartsWith(OperationActor.TOO_MANY_ROLES_MESSAGE, refusal.Message, StringComparison.Ordinal);
		Assert.Equal("roles", refusal.ParamName);
	}

	/// <summary>
	/// Verifies that an identity or a role with a surrogate that has no partner is refused with the fixed message, because it is not valid text and could not be written to a log or an audit sink as it is.
	/// </summary>
	[Fact]
	public void Constructor_WithAnUnpairedSurrogate_ThrowsTheFixedMessage()
	{
		foreach (string text in UnpairedSurrogates)
		{
			// Act
			ArgumentException forId = Assert.Throws<ArgumentException>(() => new OperationActor(text));
			ArgumentException forRole = Assert.Throws<ArgumentException>(() => new OperationActor("alice", [text]));

			// Assert
			Assert.StartsWith(OperationActor.INVALID_ID_MESSAGE, forId.Message, StringComparison.Ordinal);
			Assert.StartsWith(OperationActor.INVALID_ROLE_MESSAGE, forRole.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that text outside ASCII is accepted when it is plain text: accented letters, letters of other scripts, and a character outside the basic plane that is written as a pair of surrogates.
	/// </summary>
	[Fact]
	public void Constructor_AcceptsPlainTextOutsideAscii_IncludingASurrogatePair()
	{
		// Arrange
		string[] texts = ["zoë", "田中", "العربية", "ali😀ce", "𠀋"];

		foreach (string text in texts)
		{
			// Act
			OperationActor actor = new(text, [text]);

			// Assert
			Assert.Equal(text, actor.Id);
			Assert.Equal([text], actor.Roles);
		}
	}

	/// <summary>
	/// Verifies that two actors with the same identity and the same roles in the same order are equal and have the same hash code, whether or not they are the same instance.
	/// </summary>
	[Fact]
	public void Equals_WithTheSameIdentityAndRoles_IsTrue_AndTheHashCodesAgree()
	{
		// Arrange
		List<string> roles = ["operator", "auditor"];
		OperationActor first = new("alice", ["operator", "auditor"]);
		OperationActor second = new("alice", roles);

		// Assert
		Assert.Equal(first, second);
		Assert.True(first == second);
		Assert.False(first != second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.Equal(new OperationActor("bob"), new OperationActor("bob", null));
	}

	/// <summary>
	/// Verifies that actors differ when the identity, a role, the number of roles or the order of the roles differs, and that the comparison is case sensitive.
	/// </summary>
	[Fact]
	public void Equals_WithADifferentIdentityOrRoles_IsFalse()
	{
		// Arrange
		OperationActor actor = new("alice", ["operator", "auditor"]);

		// Assert
		Assert.NotEqual(actor, new OperationActor("bob", ["operator", "auditor"]));
		Assert.NotEqual(actor, new OperationActor("alice", ["operator"]));
		Assert.NotEqual(actor, new OperationActor("alice", ["auditor", "operator"]));
		Assert.NotEqual(actor, new OperationActor("alice", ["operator", "auditor", "admin"]));
		Assert.NotEqual(actor, new OperationActor("alice"));
		Assert.NotEqual(actor, new OperationActor("Alice", ["operator", "auditor"]));
		Assert.NotEqual(actor, new OperationActor("alice", ["Operator", "auditor"]));
	}

	/// <summary>
	/// Verifies that an actor equals the very same instance and does not equal nothing.
	/// </summary>
	/// <param name="sameInstance"><see langword="true"/> to compare the actor with itself, <see langword="false"/> to compare it with nothing.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Equals_WithTheSameInstanceOrNothing_IsTrueOnlyForTheInstance(bool sameInstance)
	{
		// Arrange
		OperationActor actor = new("alice", ["operator"]);
		OperationActor? other = sameInstance ? actor : null;

		// Act
		bool equal = actor.Equals(other);

		// Assert
		Assert.Equal(sameInstance, equal);
	}

	/// <summary>
	/// Verifies that two targets that differ in nothing but the instance of an equal actor are equal, so the actor does not break the value equality that the target had before it carried one.
	/// </summary>
	[Fact]
	public void DeviceTarget_WithEqualActors_IsEqual()
	{
		// Arrange
		DeviceTarget first = new("r1.example.com") { Actor = new OperationActor("alice", ["operator"]) };
		DeviceTarget second = new("r1.example.com") { Actor = new OperationActor("alice", ["operator"]) };
		DeviceTarget other = new("r1.example.com") { Actor = new OperationActor("bob", ["operator"]) };

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.NotEqual(first, other);
		Assert.NotEqual(first, new DeviceTarget("r1.example.com"));
	}

	/// <summary>
	/// Verifies that the text of an actor names the identity and does not list the roles.
	/// </summary>
	[Fact]
	public void ToString_PrintsTheIdentityOnly()
	{
		// Arrange
		OperationActor actor = new("alice", ["operator"]);

		// Act
		string text = actor.ToString();

		// Assert
		Assert.Equal("OperationActor { alice }", text);
	}
}
