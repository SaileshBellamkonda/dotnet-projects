// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="CommandPolicy"/>, the reference policy over deny and allow patterns: what it allows and denies, in which order the lists count, how it treats case, white space and a batch, that it runs only on the linear-time
/// engine, and that the patterns it refuses when it is built are refused with fixed text that never repeats them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandPolicyTests
{
	private static CommandPolicy Policy(Action<CommandPolicyOptions> configure)
	{
		CommandPolicyOptions options = new();
		configure(options);
		return CommandPolicy.Create(options, nameof(configure));
	}

	private static CommandPolicyDecision Evaluate(CommandPolicy policy, params IReadOnlyList<string> commands) => policy.Evaluate(PolicyContexts.For(DeviceOperationKind.SendCommands), commands);

	/// <summary>
	/// Verifies that a policy with no pattern allows every command: an empty list of allowed patterns means that everything not denied is allowed.
	/// </summary>
	[Fact]
	public void Evaluate_WithNoPatterns_AllowsEverything()
	{
		// Arrange
		CommandPolicy policy = Policy(static _ => { });

		// Act
		CommandPolicyDecision decision = Evaluate(policy, "reload", "write erase", string.Empty);

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal("policy.allowed", decision.ReasonCode);
	}

	/// <summary>
	/// Verifies that a command which matches a deny pattern is denied with the code <c>policy.denied</c>, and that a command which matches none is allowed.
	/// </summary>
	[Fact]
	public void Evaluate_WithADenyPattern_DeniesWhatMatches_AndAllowsTheRest()
	{
		// Arrange
		CommandPolicy policy = Policy(static o => o.DenyPatterns.Add(@"^(reload|write erase)\b"));

		// Act
		CommandPolicyDecision denied = Evaluate(policy, "reload in 5");
		CommandPolicyDecision alsoDenied = Evaluate(policy, "write erase");
		CommandPolicyDecision allowed = Evaluate(policy, "show version");

		// Assert
		Assert.False(denied.Allowed);
		Assert.Equal("policy.denied", denied.ReasonCode);
		Assert.False(alsoDenied.Allowed);
		Assert.True(allowed.Allowed);
	}

	/// <summary>
	/// Verifies that a pattern is searched for anywhere in the command and not matched against the whole of it, so that a pattern is anchored with <c>^</c> and <c>$</c> when it must be.
	/// </summary>
	[Fact]
	public void Evaluate_SearchesThePatternAnywhereInTheCommand()
	{
		// Arrange
		CommandPolicy search = Policy(static o => o.DenyPatterns.Add("reload"));
		CommandPolicy anchored = Policy(static o => o.DenyPatterns.Add("^reload$"));

		// Act and Assert
		Assert.False(Evaluate(search, "show reload cause").Allowed);
		Assert.True(Evaluate(anchored, "show reload cause").Allowed);
		Assert.False(Evaluate(anchored, "reload").Allowed);
	}

	/// <summary>
	/// Verifies the allow-list mode: with at least one allowed pattern only a command that matches one is allowed, and any other command is denied with the code <c>policy.not-allowed</c>.
	/// </summary>
	[Fact]
	public void Evaluate_WithAnAllowList_AllowsOnlyWhatMatches()
	{
		// Arrange
		CommandPolicy policy = Policy(static o =>
		{
			o.AllowPatterns.Add("^show ");
			o.AllowPatterns.Add("^ping ");
		});

		// Act
		CommandPolicyDecision show = Evaluate(policy, "show version");
		CommandPolicyDecision ping = Evaluate(policy, "ping 10.0.0.1");
		CommandPolicyDecision other = Evaluate(policy, "configure terminal");

		// Assert
		Assert.True(show.Allowed);
		Assert.True(ping.Allowed);
		Assert.False(other.Allowed);
		Assert.Equal("policy.not-allowed", other.ReasonCode);
	}

	/// <summary>
	/// Verifies that a deny pattern wins over an allow pattern: a command that matches both is denied with the code <c>policy.denied</c>.
	/// </summary>
	[Fact]
	public void Evaluate_WhenACommandMatchesBothLists_DenyWins()
	{
		// Arrange
		CommandPolicy policy = Policy(static o =>
		{
			o.AllowPatterns.Add("^show ");
			o.DenyPatterns.Add("running-config");
		});

		// Act
		CommandPolicyDecision decision = Evaluate(policy, "show running-config");

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal("policy.denied", decision.ReasonCode);
		Assert.True(Evaluate(policy, "show version").Allowed);
	}

	/// <summary>
	/// Verifies that a batch is checked command by command and that one denied command denies the whole batch, with the code of the first command that fails.
	/// </summary>
	[Fact]
	public void Evaluate_WithABatch_OneDeniedCommandDeniesTheWholeBatch_WithTheCodeOfTheFirstFailure()
	{
		// Arrange
		CommandPolicy policy = Policy(static o =>
		{
			o.AllowPatterns.Add("^(show|reload)");
			o.DenyPatterns.Add("^reload");
		});

		// Act
		CommandPolicyDecision allowed = Evaluate(policy, "show version", "show clock");
		CommandPolicyDecision denied = Evaluate(policy, "show version", "reload", "show clock");
		CommandPolicyDecision firstFailureWins = Evaluate(policy, "show version", "configure terminal", "reload");

		// Assert
		Assert.True(allowed.Allowed);
		Assert.False(denied.Allowed);
		Assert.Equal("policy.denied", denied.ReasonCode);
		Assert.Equal("policy.not-allowed", firstFailureWins.ReasonCode);
	}

	/// <summary>
	/// Verifies that an empty list of commands is allowed in either mode, since there is nothing to deny.
	/// </summary>
	[Fact]
	public void Evaluate_WithNoCommands_Allows()
	{
		// Arrange
		CommandPolicy denyOnly = Policy(static o => o.DenyPatterns.Add("reload"));
		CommandPolicy allowList = Policy(static o => o.AllowPatterns.Add("^show "));

		// Act and Assert
		Assert.True(denyOnly.Evaluate(PolicyContexts.For(DeviceOperationKind.SendConfig), []).Allowed);
		Assert.True(allowList.Evaluate(PolicyContexts.For(DeviceOperationKind.SendConfig), []).Allowed);
	}

	/// <summary>
	/// Verifies that an empty command matches no pattern, so that it is allowed by a policy with deny patterns only and denied by an allow list.
	/// </summary>
	[Fact]
	public void Evaluate_WithAnEmptyCommand_MatchesNoPattern()
	{
		// Arrange
		CommandPolicy denyOnly = Policy(static o => o.DenyPatterns.Add("reload"));
		CommandPolicy allowList = Policy(static o => o.AllowPatterns.Add("^show "));

		// Act and Assert
		Assert.True(Evaluate(denyOnly, string.Empty).Allowed);
		Assert.False(Evaluate(allowList, string.Empty).Allowed);
	}

	/// <summary>
	/// Verifies that matching ignores case by default, in both lists, and that it respects case when the options say so.
	/// </summary>
	[Fact]
	public void Evaluate_IgnoresCaseByDefault_AndRespectsItWhenAsked()
	{
		// Arrange
		CommandPolicy insensitive = Policy(static o => o.DenyPatterns.Add("^reload"));
		CommandPolicy insensitiveAllow = Policy(static o => o.AllowPatterns.Add("^show "));
		CommandPolicy sensitive = Policy(static o =>
		{
			o.IgnoreCase = false;
			o.DenyPatterns.Add("^reload");
		});

		// Act and Assert
		Assert.True(new CommandPolicyOptions().IgnoreCase);
		Assert.False(Evaluate(insensitive, "RELOAD").Allowed);
		Assert.False(Evaluate(insensitive, "Reload in 5").Allowed);
		Assert.True(Evaluate(insensitiveAllow, "SHOW VERSION").Allowed);
		Assert.True(Evaluate(sensitive, "RELOAD").Allowed);
		Assert.False(Evaluate(sensitive, "reload").Allowed);
	}

	/// <summary>
	/// Verifies that white space around a command is not part of what the patterns see, so that leading blanks or a tab cannot slip a command past an anchored pattern.
	/// </summary>
	[Fact]
	public void Evaluate_IgnoresWhiteSpaceAroundTheCommand()
	{
		// Arrange
		CommandPolicy deny = Policy(static o => o.DenyPatterns.Add("^reload$"));
		CommandPolicy allow = Policy(static o => o.AllowPatterns.Add("^show version$"));

		// Act and Assert
		Assert.False(Evaluate(deny, "   reload").Allowed);
		Assert.False(Evaluate(deny, "\treload \t").Allowed);
		Assert.True(Evaluate(allow, "  show version  ").Allowed);
	}

	/// <summary>
	/// Verifies that the engine is the linear-time one: a pattern that would take exponential time on a backtracking engine is answered at once on a long line that nearly matches it.
	/// </summary>
	[Fact]
	public void Evaluate_RunsOnTheLinearTimeEngine()
	{
		// Arrange
		CommandPolicy policy = Policy(static o => o.DenyPatterns.Add("^(a+)+$"));
		string nearMiss = new string('a', 60_000) + "!";
		long start = TimeProvider.System.GetTimestamp();

		// Act
		CommandPolicyDecision decision = Evaluate(policy, nearMiss);
		TimeSpan elapsed = TimeProvider.System.GetElapsedTime(start);

		// Assert
		Assert.True(decision.Allowed);
		Assert.True(elapsed < TimeSpan.FromSeconds(10), $"The match took {elapsed}.");
		Assert.False(Evaluate(policy, new string('a', 60_000)).Allowed);
	}

	/// <summary>
	/// Verifies that a pattern of exactly 1024 characters is accepted.
	/// </summary>
	[Fact]
	public void Create_AcceptsAPatternOfTheLongestLength()
	{
		// Arrange
		string longest = "^" + new string('a', 1023);

		// Act
		CommandPolicy policy = Policy(o => o.DenyPatterns.Add(longest));

		// Assert
		Assert.False(Evaluate(policy, new string('a', 1023)).Allowed);
	}

	/// <summary>
	/// Verifies that a pattern which is null, empty or white space is refused when the policy is built, in either list, with a fixed message.
	/// </summary>
	/// <param name="deny">Whether the pattern is in the deny list; otherwise it is in the allow list.</param>
	/// <param name="pattern">The pattern.</param>
	[Theory]
	[InlineData(true, null)]
	[InlineData(true, "")]
	[InlineData(true, "  ")]
	[InlineData(true, "\t")]
	[InlineData(false, null)]
	[InlineData(false, "")]
	[InlineData(false, "  ")]
	public void Create_RefusesABlankPattern(bool deny, string? pattern)
	{
		// Arrange
		CommandPolicyOptions options = new();
		(deny ? options.DenyPatterns : options.AllowPatterns).Add(pattern!);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => CommandPolicy.Create(options, "configure"));

		// Assert
		Assert.StartsWith("A command policy pattern is null, empty or white space.", failure.Message, StringComparison.Ordinal);
		Assert.Equal("configure", failure.ParamName);
		Assert.Null(failure.InnerException);
	}

	/// <summary>
	/// Verifies that a pattern of more than 1024 characters is refused, in either list, with a fixed message that does not repeat it.
	/// </summary>
	/// <param name="deny">Whether the pattern is in the deny list; otherwise it is in the allow list.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Create_RefusesAPatternThatIsTooLong(bool deny)
	{
		// Arrange
		string tooLong = "secret-token-4711" + new string('a', 1010);
		CommandPolicyOptions options = new();
		(deny ? options.DenyPatterns : options.AllowPatterns).Add(tooLong);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => CommandPolicy.Create(options, "configure"));

		// Assert
		Assert.StartsWith("A command policy pattern has more than 1024 characters.", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-token-4711", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
	}

	/// <summary>Gets patterns that are not regular expressions.</summary>
	/// <value>The patterns.</value>
	public static TheoryData<string> InvalidPatterns =>
	[
		"secret-token-4711(",
		"secret-token-4711[",
		"secret-token-4711)",
		"secret-token-4711{2,1}",
		"*secret-token-4711",
		"secret-token-4711\\",
	];

	/// <summary>
	/// Verifies that a pattern which is not a regular expression is refused, in either list, with a fixed message that does not repeat the pattern and does not chain the parser's exception, which quotes it.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	[Theory]
	[MemberData(nameof(InvalidPatterns))]
	public void Create_RefusesAPatternThatIsNotARegularExpression_WithoutRepeatingIt(string pattern)
	{
		// Arrange
		CommandPolicyOptions deny = new();
		deny.DenyPatterns.Add(pattern);
		CommandPolicyOptions allow = new();
		allow.AllowPatterns.Add(pattern);

		// Act
		ArgumentException fromDeny = Assert.Throws<ArgumentException>(() => CommandPolicy.Create(deny, "configure"));
		ArgumentException fromAllow = Assert.Throws<ArgumentException>(() => CommandPolicy.Create(allow, "configure"));

		// Assert
		ArgumentException[] failures = [fromDeny, fromAllow];
		foreach (ArgumentException failure in failures)
		{
			Assert.StartsWith("A command policy pattern is not a valid regular expression.", failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("secret-token-4711", failure.ToString(), StringComparison.Ordinal);
			Assert.Null(failure.InnerException);
		}
	}

	/// <summary>Gets patterns that are regular expressions only a backtracking engine can run.</summary>
	/// <value>The patterns.</value>
	public static TheoryData<string> BacktrackingPatterns =>
	[
		"(?=secret-token-4711)",
		"(?!secret-token-4711)",
		"(?<=secret-token-4711)x",
		"(?<!secret-token-4711)x",
		"(secret-token-4711)\\1",
		"(?>secret-token-4711)",
		"(?(secret-token-4711)a|b)",
	];

	/// <summary>
	/// Verifies that a pattern which only the backtracking engine can run (a lookaround, a back reference, an atomic group, a conditional) is refused, in either list, with a fixed message that does not repeat it: there is no fallback
	/// to an engine that a crafted command could make slow.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	[Theory]
	[MemberData(nameof(BacktrackingPatterns))]
	public void Create_RefusesAPatternThatNeedsTheBacktrackingEngine_WithoutRepeatingIt(string pattern)
	{
		// Arrange
		CommandPolicyOptions deny = new();
		deny.DenyPatterns.Add(pattern);
		CommandPolicyOptions allow = new();
		allow.AllowPatterns.Add(pattern);

		// Act
		ArgumentException fromDeny = Assert.Throws<ArgumentException>(() => CommandPolicy.Create(deny, "configure"));
		ArgumentException fromAllow = Assert.Throws<ArgumentException>(() => CommandPolicy.Create(allow, "configure"));

		// Assert
		ArgumentException[] failures = [fromDeny, fromAllow];
		foreach (ArgumentException failure in failures)
		{
			Assert.StartsWith("A command policy pattern uses a construct that the linear-time regular expression engine cannot run.", failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("secret-token-4711", failure.ToString(), StringComparison.Ordinal);
			Assert.Null(failure.InnerException);
		}
	}

	/// <summary>
	/// Verifies that the lists are copied when the policy is built, so that a change to the options afterwards changes nothing.
	/// </summary>
	[Fact]
	public void Create_CopiesTheListsAtOnce()
	{
		// Arrange
		CommandPolicyOptions options = new();
		options.DenyPatterns.Add("^reload");
		CommandPolicy policy = CommandPolicy.Create(options, "configure");

		// Act
		options.DenyPatterns.Clear();
		options.AllowPatterns.Add("^never$");
		options.IgnoreCase = false;

		// Assert
		Assert.False(Evaluate(policy, "RELOAD").Allowed);
		Assert.True(Evaluate(policy, "show version").Allowed);
	}

	/// <summary>
	/// Verifies that the arguments of the factory and of an evaluation are checked.
	/// </summary>
	[Fact]
	public void Arguments_AreChecked()
	{
		// Arrange
		CommandPolicy policy = Policy(static _ => { });

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicy.Create(null!, "configure"));
		_ = Assert.Throws<ArgumentNullException>(() => policy.Evaluate(PolicyContexts.For(DeviceOperationKind.SendCommand), null!));
		_ = Assert.Throws<ArgumentNullException>(() => policy.Evaluate(PolicyContexts.For(DeviceOperationKind.SendCommand), [null!]));
		_ = Assert.Throws<ArgumentNullException>(() => policy.Evaluate(null!, ["show version"]));
	}

	/// <summary>
	/// Verifies that the reference policy judges the text alone: the same commands get the same decision for every kind of call, device type and credential domain.
	/// </summary>
	[Fact]
	public void Evaluate_JudgesTheCommandsWhateverTheContextIs()
	{
		// Arrange
		CommandPolicy policy = Policy(static o => o.DenyPatterns.Add("^reload"));
		PolicyContext linux = PolicyContexts.For(DeviceOperationKind.SendCommand);
		PolicyContext cisco = new() { Kind = DeviceOperationKind.SendConfig, Host = "r1.example.com", Port = 22, DeviceType = "cisco_ios", Identity = "r1.example.com:22", CredentialDomain = "lab" };

		// Act and Assert
		Assert.False(policy.Evaluate(linux, ["reload"]).Allowed);
		Assert.False(policy.Evaluate(cisco, ["reload"]).Allowed);
		Assert.True(policy.Evaluate(linux, ["show version"]).Allowed);
		Assert.True(policy.Evaluate(cisco, ["show version"]).Allowed);
	}

	/// <summary>
	/// Verifies that a decision never repeats the command or the pattern: its only text is the reason code.
	/// </summary>
	[Fact]
	public void Evaluate_DecisionNeverRepeatsTheCommandOrThePattern()
	{
		// Arrange
		CommandPolicy policy = Policy(static o => o.DenyPatterns.Add("secret-pattern-4711"));

		// Act
		CommandPolicyDecision decision = Evaluate(policy, "enable password secret-pattern-4711");

		// Assert
		Assert.False(decision.Allowed);
		Assert.DoesNotContain("secret-pattern-4711", decision.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("4711", decision.ReasonCode, StringComparison.Ordinal);
	}
}
