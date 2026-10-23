// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="ApprovalDecision"/> and <see cref="CommandPolicyDecision"/>: the two helpers, the default codes, and the grammar of a reason code, which is what keeps a hook or a policy from putting free text, a host
/// or a command into the message of a refusal.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReasonCodeTests
{
	/// <summary>Gets the reason codes that the grammar accepts.</summary>
	/// <value>The codes.</value>
	public static TheoryData<string> ValidCodes =>
	[
		"a",
		"denied",
		"approval.denied",
		"change-window.closed",
		"ticket_missing",
		"cr4711",
		"a.b-c_d.e",
		new string('a', 64),
	];

	/// <summary>Gets the reason codes that the grammar refuses.</summary>
	/// <value>The codes.</value>
	public static TheoryData<string> InvalidCodes =>
	[
		string.Empty,
		" ",
		"Denied",
		"1denied",
		"-denied",
		".denied",
		"denied.",
		"denied-",
		"denied_",
		"de..nied",
		"de.-nied",
		"de nied",
		"device.example.com refused",
		"denied\r\nforged",
		"dénied",
		new string('a', 65),
	];

	/// <summary>
	/// Verifies that the helper for an allowance gives the documented default code, and a code that the caller names.
	/// </summary>
	[Fact]
	public void Allow_GivesAnAllowanceWithTheDefaultOrTheNamedCode()
	{
		// Act
		ApprovalDecision byDefault = ApprovalDecision.Allow();
		ApprovalDecision named = ApprovalDecision.Allow("change-window.open");

		// Assert
		Assert.True(byDefault.Allowed);
		Assert.Equal("approval.allowed", byDefault.ReasonCode);
		Assert.Equal(ApprovalDecision.ALLOWED_CODE, byDefault.ReasonCode);
		Assert.True(named.Allowed);
		Assert.Equal("change-window.open", named.ReasonCode);
	}

	/// <summary>
	/// Verifies that the helper for a denial gives the documented default code, and a code that the caller names.
	/// </summary>
	[Fact]
	public void Deny_GivesADenialWithTheDefaultOrTheNamedCode()
	{
		// Act
		ApprovalDecision byDefault = ApprovalDecision.Deny();
		ApprovalDecision named = ApprovalDecision.Deny("change-window.closed");

		// Assert
		Assert.False(byDefault.Allowed);
		Assert.Equal("approval.denied", byDefault.ReasonCode);
		Assert.Equal(ApprovalDecision.DENIED_CODE, byDefault.ReasonCode);
		Assert.False(named.Allowed);
		Assert.Equal("change-window.closed", named.ReasonCode);
	}

	/// <summary>
	/// Verifies that a decision built with an initializer keeps its two members, and that records with the same members are equal.
	/// </summary>
	[Fact]
	public void Decision_BuiltWithAnInitializer_KeepsItsMembers()
	{
		// Act
		ApprovalDecision decision = new() { Allowed = true, ReasonCode = "ticket.ok" };

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal("ticket.ok", decision.ReasonCode);
		Assert.Equal(new ApprovalDecision { Allowed = true, ReasonCode = "ticket.ok" }, decision);
	}

	/// <summary>
	/// Verifies that every code of the grammar is accepted, by the initializer and by both helpers, for the decision of a hook.
	/// </summary>
	/// <param name="code">The reason code.</param>
	[Theory]
	[MemberData(nameof(ValidCodes))]
	public void ApprovalDecision_AcceptsEveryCodeOfTheGrammar(string code)
	{
		// Act
		ApprovalDecision built = new() { Allowed = false, ReasonCode = code };

		// Assert
		Assert.Equal(code, built.ReasonCode);
		Assert.Equal(code, ApprovalDecision.Allow(code).ReasonCode);
		Assert.Equal(code, ApprovalDecision.Deny(code).ReasonCode);
	}

	/// <summary>
	/// Verifies that a code outside the grammar is refused by the initializer and by both helpers with a fixed message that does not repeat the code.
	/// </summary>
	/// <param name="code">The reason code.</param>
	[Theory]
	[MemberData(nameof(InvalidCodes))]
	public void ApprovalDecision_RefusesACodeOutsideTheGrammar_WithoutRepeatingIt(string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);

		// Act
		ArgumentException fromInitializer = Assert.ThrowsAny<ArgumentException>(() => new ApprovalDecision { Allowed = false, ReasonCode = code });
		ArgumentException fromAllow = Assert.ThrowsAny<ArgumentException>(() => ApprovalDecision.Allow(code));
		ArgumentException fromDeny = Assert.ThrowsAny<ArgumentException>(() => ApprovalDecision.Deny(code));

		// Assert
		ArgumentException[] failures = [fromInitializer, fromAllow, fromDeny];
		foreach (ArgumentException failure in failures)
		{
			Assert.Contains("reason code", failure.Message, StringComparison.OrdinalIgnoreCase);
			if (code.Length > 1)
			{
				Assert.DoesNotContain(code, failure.Message, StringComparison.Ordinal);
			}
		}
	}

	/// <summary>
	/// Verifies that a missing code is refused with an <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void ApprovalDecision_RefusesANullCode()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new ApprovalDecision { Allowed = true, ReasonCode = null! });
		_ = Assert.Throws<ArgumentNullException>(static () => ApprovalDecision.Allow(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => ApprovalDecision.Deny(null!));
	}

	/// <summary>
	/// Verifies that the helper for an allowance of a policy gives the documented default code, and a code that the caller names.
	/// </summary>
	[Fact]
	public void CommandPolicyDecision_Allow_GivesAnAllowanceWithTheDefaultOrTheNamedCode()
	{
		// Act
		CommandPolicyDecision byDefault = CommandPolicyDecision.Allow();
		CommandPolicyDecision named = CommandPolicyDecision.Allow("read-only.show");

		// Assert
		Assert.True(byDefault.Allowed);
		Assert.Equal("policy.allowed", byDefault.ReasonCode);
		Assert.Equal(CommandPolicyDecision.ALLOWED_CODE, byDefault.ReasonCode);
		Assert.True(named.Allowed);
		Assert.Equal("read-only.show", named.ReasonCode);
	}

	/// <summary>
	/// Verifies that the helper for a denial of a policy gives the documented default code, and a code that the caller names.
	/// </summary>
	[Fact]
	public void CommandPolicyDecision_Deny_GivesADenialWithTheDefaultOrTheNamedCode()
	{
		// Act
		CommandPolicyDecision byDefault = CommandPolicyDecision.Deny();
		CommandPolicyDecision named = CommandPolicyDecision.Deny("read-only.write");

		// Assert
		Assert.False(byDefault.Allowed);
		Assert.Equal("policy.denied", byDefault.ReasonCode);
		Assert.Equal(CommandPolicyDecision.DENIED_CODE, byDefault.ReasonCode);
		Assert.False(named.Allowed);
		Assert.Equal("read-only.write", named.ReasonCode);
	}

	/// <summary>
	/// Verifies that a decision of a policy built with an initializer keeps its two members.
	/// </summary>
	[Fact]
	public void CommandPolicyDecision_BuiltWithAnInitializer_KeepsItsMembers()
	{
		// Act
		CommandPolicyDecision decision = new() { Allowed = false, ReasonCode = "read-only.write" };

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal("read-only.write", decision.ReasonCode);
		Assert.Equal(new CommandPolicyDecision { Allowed = false, ReasonCode = "read-only.write" }, decision);
	}

	/// <summary>
	/// Verifies that the policy decision accepts the codes of the same grammar and refuses the others without repeating them.
	/// </summary>
	/// <param name="code">The reason code.</param>
	[Theory]
	[MemberData(nameof(ValidCodes))]
	public void CommandPolicyDecision_AcceptsEveryCodeOfTheGrammar(string code)
	{
		// Act
		CommandPolicyDecision built = new() { Allowed = true, ReasonCode = code };

		// Assert
		Assert.Equal(code, built.ReasonCode);
		Assert.Equal(code, CommandPolicyDecision.Allow(code).ReasonCode);
		Assert.Equal(code, CommandPolicyDecision.Deny(code).ReasonCode);
	}

	/// <summary>
	/// Verifies that the policy decision refuses a code outside the grammar, with a fixed message that does not repeat the code.
	/// </summary>
	/// <param name="code">The reason code.</param>
	[Theory]
	[MemberData(nameof(InvalidCodes))]
	public void CommandPolicyDecision_RefusesACodeOutsideTheGrammar_WithoutRepeatingIt(string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);

		// Act
		ArgumentException fromInitializer = Assert.ThrowsAny<ArgumentException>(() => new CommandPolicyDecision { Allowed = false, ReasonCode = code });
		ArgumentException fromAllow = Assert.ThrowsAny<ArgumentException>(() => CommandPolicyDecision.Allow(code));
		ArgumentException fromDeny = Assert.ThrowsAny<ArgumentException>(() => CommandPolicyDecision.Deny(code));

		// Assert
		ArgumentException[] failures = [fromInitializer, fromAllow, fromDeny];
		foreach (ArgumentException failure in failures)
		{
			Assert.Contains("reason code", failure.Message, StringComparison.OrdinalIgnoreCase);
			if (code.Length > 1)
			{
				Assert.DoesNotContain(code, failure.Message, StringComparison.Ordinal);
			}
		}
	}

	/// <summary>
	/// Verifies that a missing code of a policy decision is refused with an <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void CommandPolicyDecision_RefusesANullCode()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new CommandPolicyDecision { Allowed = true, ReasonCode = null! });
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyDecision.Allow(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyDecision.Deny(null!));
	}

	/// <summary>
	/// Verifies that the one reason code of a call to a gate or to a guard that did not answer within the time bound is pinned, and that it is inside the grammar, so that a decision can carry it.
	/// </summary>
	[Fact]
	public void TimedOutCode_IsPinned_AndInsideTheGrammar()
	{
		// Act and Assert
		Assert.Equal("governance.timeout", ReasonCodes.TIMED_OUT_CODE);
		Assert.True(ReasonCodes.IsValid(ReasonCodes.TIMED_OUT_CODE));
		Assert.Equal(ReasonCodes.TIMED_OUT_CODE, CommandPolicyDecision.Deny(ReasonCodes.TIMED_OUT_CODE).ReasonCode);
		Assert.Equal(ReasonCodes.TIMED_OUT_CODE, ConnectionGuardDecision.Deny(ReasonCodes.TIMED_OUT_CODE).ReasonCode);
	}
}
