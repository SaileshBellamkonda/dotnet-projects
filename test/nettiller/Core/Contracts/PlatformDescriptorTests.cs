// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of <see cref="PlatformDescriptor"/>: validation that reports every problem at once, the rules between parts, normalization, and copying.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformDescriptorTests
{
	private const string PATTERN_MARKER = "pattern-marker-9f3a";

	private static readonly Dictionary<string, Func<PlatformDescriptor, PlatformDescriptor>> _breakages = new(StringComparer.Ordinal)
	{
		["name-upper"] = static d => d with { Name = "Cisco" },
		["alias-duplicate"] = static d => d with { Aliases = ["cisco_ios"] },
		["accepted-logins-empty"] = static d => d with { AcceptedLogins = [] },
		["accepted-login-duplicate"] = static d => d with { AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.TransportAuthenticated] },
		["accepted-login-unspecified"] = static d => d with { AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.Unspecified] },
		["template-upper"] = static d => d with { TemplatePlatform = "IOS" },
		["fallback-upper"] = static d => d with { TemplateFallbackPlatforms = ["IOS"] },
		["fallback-empty"] = static d => d with { TemplateFallbackPlatforms = [string.Empty] },
		["fallback-duplicate"] = static d => d with { TemplateFallbackPlatforms = ["cisco_ios", "cisco_ios"] },
		["pty-rows-zero"] = static d => d with { Terminal = d.Terminal with { PtyRows = 0 } },
		["pty-columns-large"] = static d => d with { Terminal = d.Terminal with { PtyColumns = 70000 } },
		["return-empty"] = static d => d with { Terminal = d.Terminal with { EnterSequence = string.Empty } },
		["interrupt-empty"] = static d => d with { Terminal = d.Terminal with { InterruptSequence = string.Empty } },
		["prompt-nothing"] = static d => d with { Prompt = d.Prompt with { Terminators = [], Pattern = null } },
		["prompt-terminator-space"] = static d => d with { Prompt = d.Prompt with { Terminators = ["# "] } },
		["prompt-pattern-invalid"] = static d => d with { Prompt = d.Prompt with { Pattern = "(" } },
		["prompt-pattern-empty-match"] = static d => d with { Prompt = d.Prompt with { Pattern = "x*" } },
		["prompt-pattern-unsupported-option"] = static d => d with { Prompt = d.Prompt with { Pattern = "(?=a)b", PatternOptions = RegexOptions.NonBacktracking } },
		["mode-unknown"] = static d => d with { Prompt = d.Prompt with { Modes = [new ModeRule { Mode = PlatformMode.Unknown, Pattern = "#" }, .. d.Prompt.Modes] } },
		["setup-newline"] = static d => d with { Setup = [d.Setup[0] with { Command = "a\nb" }, d.Setup[1]] },
		["setup-no-echo-no-expect"] = static d => d with { Setup = [d.Setup[0], d.Setup[1] with { VerifyEcho = false }] },
		["setup-two-paging"] = static d => d with { Setup = [.. d.Setup, new SetupStep { Command = "terminal length 0", Role = SetupStepRole.Paging }] },
		["setup-refresh-after-base-prompt-after-setup"] = static d => d with
		{
			Prompt = d.Prompt with { BasePromptAfterSetup = true },
			Setup = [d.Setup[0], d.Setup[1] with { RefreshPrompt = true }],
		},
		["enable-unanchored"] = static d => d with { Enable = d.Enable! with { SecretPattern = "ssword" } },
		["enable-without-rule"] = static d => d with { Prompt = d.Prompt with { Modes = [.. d.Prompt.Modes.Where(static rule => rule.Mode != PlatformMode.Enable)] } },
		["enable-rule-without-step"] = static d => d with { Enable = null },
		["config-without-commit-model"] = static d => d with { Commit = new CommitSpec() },
		["no-config-with-commit"] = static d => d with { Config = null },
		["config-mode-rule-missing"] = static d => d with { Prompt = d.Prompt with { Modes = [d.Prompt.Modes[1], d.Prompt.Modes[2]] } },
		["errorpattern-source-empty"] = static d => d with { ErrorPatterns = [d.ErrorPatterns[0] with { Source = " " }] },
		["errorpattern-invalid"] = static d => d with { ErrorPatterns = [d.ErrorPatterns[0] with { Pattern = "(" }] },
		["errorpattern-commit-scope-on-immediate"] = static d => d with { ErrorPatterns = [d.ErrorPatterns[0] with { Scope = ErrorScope.Commit }] },
		["candidate-without-lifetime"] = static d => d with { Commit = new CommitSpec { Model = CommitModel.Candidate, Command = "commit", EmptyReplyIsSuccess = true } },
		["candidate-without-success-marker"] = static d => d with { Commit = new CommitSpec { Model = CommitModel.Candidate, Lifetime = CandidateLifetime.Session, Command = "commit" } },
		["candidate-discard-without-command"] = static d => d with
		{
			Commit = new CommitSpec { Model = CommitModel.Candidate, Lifetime = CandidateLifetime.Persistent, Command = "commit", EmptyReplyIsSuccess = true, DiscardOnEntry = true },
		},
		["immediate-with-lifetime"] = static d => d with { Commit = new CommitSpec { Model = CommitModel.Immediate, Lifetime = CandidateLifetime.Session } },
		["comment-feature-without-template"] = static d => d with
		{
			Commit = new CommitSpec { Model = CommitModel.Candidate, Lifetime = CandidateLifetime.Session, Command = "commit", EmptyReplyIsSuccess = true, Features = CommitFeatures.Comment },
		},
		["confirmed-without-unit"] = static d => d with
		{
			Commit = new CommitSpec
			{
				Model = CommitModel.Candidate,
				Lifetime = CandidateLifetime.Session,
				Command = "commit",
				EmptyReplyIsSuccess = true,
				Features = CommitFeatures.Confirmed,
				ConfirmedTemplate = "commit confirmed " + CommitSpec.DELAY_TOKEN,
			},
		},
		["timing-negative-settle"] = static d => d with { Timing = d.Timing with { SetupSettle = TimeSpan.FromMilliseconds(-1) } },
		["timing-zero-timeout"] = static d => d with { Timing = d.Timing with { CommitTimeout = TimeSpan.Zero } },
		["detection-priority"] = static d => d with { Detection = [d.Detection[0] with { Priority = 0 }] },
		["save-runs-in-config-without-config"] = static d => d with { Config = null, Commit = new CommitSpec(), ErrorPatterns = [], Save = new SaveSpec { Command = "save", RunsIn = PlatformMode.Config } },
		["prompt-context-pattern-invalid"] = static d => d with { Prompt = d.Prompt with { ContextLinePattern = "(" } },
		["prompt-context-pattern-empty-match"] = static d => d with { Prompt = d.Prompt with { ContextLinePattern = "x*" } },
		["prompt-context-switch-pattern-invalid"] = static d => d with { Prompt = d.Prompt with { ContextSwitchPattern = "(" } },
		["prompt-context-switch-pattern-empty-match"] = static d => d with { Prompt = d.Prompt with { ContextSwitchPattern = "x*" } },
		["prompt-argument-question-pattern-invalid"] = static d => d with { Prompt = d.Prompt with { ArgumentQuestionPattern = "(" } },
		["prompt-argument-question-pattern-empty-match"] = static d => d with { Prompt = d.Prompt with { ArgumentQuestionPattern = "x*" } },
		["prompt-pager-pattern-invalid"] = static d => d with { Prompt = d.Prompt with { PagerPattern = "(" } },
		["prompt-pager-pattern-empty-match"] = static d => d with { Prompt = d.Prompt with { PagerPattern = "x*" } },
		["prompt-pager-quit-key-empty"] = static d => d with { Prompt = d.Prompt with { PagerQuitKey = string.Empty } },
		["prompt-pager-quit-key-line-break"] = static d => d with { Prompt = d.Prompt with { PagerQuitKey = "q\n" } },
	};

	/// <summary>
	/// Verifies that a descriptor with only a name is valid, so the defaults are a consistent generic platform.
	/// </summary>
	[Fact]
	public void Validate_WithOnlyAName_ReturnsNoViolations()
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "generic" };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the generic defaults are the ones the contract documents.
	/// </summary>
	[Fact]
	public void Defaults_OfAGenericPlatform_MatchTheDocumentedValues()
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "generic" };

		// Assert
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], descriptor.AcceptedLogins);
		Assert.Equal("vt100", descriptor.Terminal.TermType);
		Assert.Equal(511, descriptor.Terminal.PtyColumns);
		Assert.Equal(1000, descriptor.Terminal.PtyRows);
		Assert.Equal("\n", descriptor.Terminal.EnterSequence);
		Assert.Equal("\u0003", descriptor.Terminal.InterruptSequence);
		Assert.False(descriptor.Terminal.RemovesEscapeSequences);
		Assert.Equal(["#", ">"], descriptor.Prompt.Terminators);
		Assert.Equal(CommitModel.None, descriptor.Commit.Model);
		Assert.Equal(TimeSpan.FromMilliseconds(200), descriptor.Timing.SetupSettle);
		Assert.Equal(TimeSpan.FromMilliseconds(200), descriptor.Timing.ModeCheckSettle);
		Assert.Equal(TimeSpan.Zero, descriptor.Timing.CommandSettle);
		Assert.False(descriptor.SupportsMultipleChannels);
		Assert.Null(descriptor.Enable);
		Assert.Null(descriptor.Config);
		Assert.Null(descriptor.Save);
	}

	/// <summary>
	/// Verifies that every rule of the validator fires on its own member, starting from a descriptor that is valid.
	/// </summary>
	[Theory]
	[InlineData("name-upper", "Name")]
	[InlineData("alias-duplicate", "Aliases[0]")]
	[InlineData("accepted-logins-empty", "AcceptedLogins")]
	[InlineData("accepted-login-duplicate", "AcceptedLogins[1]")]
	[InlineData("accepted-login-unspecified", "AcceptedLogins[1]")]
	[InlineData("template-upper", "TemplatePlatform")]
	[InlineData("fallback-upper", "TemplateFallbackPlatforms[0]")]
	[InlineData("fallback-empty", "TemplateFallbackPlatforms[0]")]
	[InlineData("fallback-duplicate", "TemplateFallbackPlatforms[1]")]
	[InlineData("pty-rows-zero", "Terminal.PtyRows")]
	[InlineData("pty-columns-large", "Terminal.PtyColumns")]
	[InlineData("return-empty", "Terminal.EnterSequence")]
	[InlineData("interrupt-empty", "Terminal.InterruptSequence")]
	[InlineData("prompt-nothing", "Prompt")]
	[InlineData("prompt-terminator-space", "Prompt.Terminators[0]")]
	[InlineData("prompt-pattern-invalid", "Prompt.Pattern")]
	[InlineData("prompt-pattern-empty-match", "Prompt.Pattern")]
	[InlineData("prompt-pattern-unsupported-option", "Prompt.Pattern")]
	[InlineData("mode-unknown", "Prompt.Modes[0].Mode")]
	[InlineData("setup-newline", "Setup[0].Command")]
	[InlineData("setup-no-echo-no-expect", "Setup[1]")]
	[InlineData("setup-two-paging", "Setup")]
	[InlineData("setup-refresh-after-base-prompt-after-setup", "Setup")]
	[InlineData("enable-unanchored", "Enable.SecretPattern")]
	[InlineData("enable-without-rule", "Prompt.Modes")]
	[InlineData("enable-rule-without-step", "Prompt.Modes")]
	[InlineData("config-without-commit-model", "Commit.Model")]
	[InlineData("no-config-with-commit", "Commit.Model")]
	[InlineData("config-mode-rule-missing", "Prompt.Modes")]
	[InlineData("errorpattern-source-empty", "ErrorPatterns[0].Source")]
	[InlineData("errorpattern-invalid", "ErrorPatterns[0].Pattern")]
	[InlineData("errorpattern-commit-scope-on-immediate", "ErrorPatterns[0].Scope")]
	[InlineData("candidate-without-lifetime", "Commit.Lifetime")]
	[InlineData("candidate-without-success-marker", "Commit")]
	[InlineData("candidate-discard-without-command", "Commit.DiscardCommand")]
	[InlineData("immediate-with-lifetime", "Commit")]
	[InlineData("comment-feature-without-template", "Commit.CommentTemplate")]
	[InlineData("confirmed-without-unit", "Commit.ConfirmUnit")]
	[InlineData("timing-negative-settle", "Timing.SetupSettle")]
	[InlineData("timing-zero-timeout", "Timing.CommitTimeout")]
	[InlineData("detection-priority", "Detection[0].Priority")]
	[InlineData("save-runs-in-config-without-config", "Save.RunsIn")]
	[InlineData("prompt-context-pattern-invalid", "Prompt.ContextLinePattern")]
	[InlineData("prompt-context-pattern-empty-match", "Prompt.ContextLinePattern")]
	[InlineData("prompt-context-switch-pattern-invalid", "Prompt.ContextSwitchPattern")]
	[InlineData("prompt-context-switch-pattern-empty-match", "Prompt.ContextSwitchPattern")]
	[InlineData("prompt-argument-question-pattern-invalid", "Prompt.ArgumentQuestionPattern")]
	[InlineData("prompt-argument-question-pattern-empty-match", "Prompt.ArgumentQuestionPattern")]
	[InlineData("prompt-pager-pattern-invalid", "Prompt.PagerPattern")]
	[InlineData("prompt-pager-pattern-empty-match", "Prompt.PagerPattern")]
	[InlineData("prompt-pager-quit-key-empty", "Prompt.PagerQuitKey")]
	[InlineData("prompt-pager-quit-key-line-break", "Prompt.PagerQuitKey")]
	public void Validate_WithABrokenRule_ReportsAViolationAtThatMember(string breakage, string path)
	{
		// Arrange
		PlatformDescriptor valid = VendorDescriptors.CiscoIos();
		Assert.Empty(valid.Validate());
		PlatformDescriptor broken = _breakages[breakage](valid);

		// Act
		IReadOnlyList<PlatformViolation> violations = broken.Validate();

		// Assert
		Assert.Contains(violations, violation => violation.Path == path);
	}

	/// <summary>
	/// Verifies that every breakage in the table is exercised by the theory above, so a rule added to the table cannot be forgotten there.
	/// </summary>
	[Fact]
	public void Breakages_EachOneIsListedByTheTheory()
	{
		// Arrange
		string source = File.ReadAllText(Path.Combine(ContractSources.TestsDirectory, "Contracts", nameof(PlatformDescriptorTests) + ".cs"));

		// Act
		string[] missing = [.. _breakages.Keys.Where(key => !source.Contains($"[InlineData(\"{key}\", ", StringComparison.Ordinal))];

		// Assert
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies that a descriptor with many problems reports all of them in one call, not only the first.
	/// </summary>
	[Fact]
	public void Validate_WithManyProblems_ReportsAllOfThemAtOnce()
	{
		// Arrange
		PlatformDescriptor descriptor = new()
		{
			Name = "Bad Name",
			Aliases = ["bad name"],
			AcceptedLogins = [],
			Terminal = new TerminalSpec { PtyRows = 0, PtyColumns = 70000, EnterSequence = string.Empty },
			Prompt = new PromptSpec { Terminators = [], Pattern = null },
			Setup = [new SetupStep { Command = "a\nb" }],
			Enable = new EnableSpec { Command = string.Empty, SecretPattern = "ssword", ExitCommand = string.Empty },
			Config = new ConfigSpec { EnterCommand = string.Empty, ExitCommand = string.Empty, TargetMode = PlatformMode.User },
			ErrorPatterns = [new ErrorPattern { Pattern = "(", Origin = PatternOrigin.Capture, Source = string.Empty }],
			Commit = new CommitSpec { Model = CommitModel.Candidate },
			Timing = new TimingSpec { SetupSettle = TimeSpan.FromSeconds(-1), CommitTimeout = TimeSpan.Zero },
			Detection = [new DetectionSignature { Command = string.Empty, Pattern = string.Empty, Priority = 0 }],
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		string[] parts = ["Name", "Aliases", "AcceptedLogins", "Terminal", "Prompt", "Setup", "Enable", "Config", "ErrorPatterns", "Commit", "Timing", "Detection"];
		foreach (string part in parts)
		{
			Assert.Contains(violations, violation => violation.Path == part || violation.Path.StartsWith(part + ".", StringComparison.Ordinal) || violation.Path.StartsWith(part + "[", StringComparison.Ordinal));
		}

		Assert.True(violations.Count >= 25, $"Expected at least 25 violations at once, got {violations.Count}.");
	}

	/// <summary>
	/// Verifies that a descriptor holding nulls where lists and parts are expected is reported, not thrown on.
	/// </summary>
	[Fact]
	public void Validate_WithNullElements_DoesNotThrowAndReportsThem()
	{
		// Arrange
		PlatformDescriptor descriptor = new()
		{
			Name = "generic",
			Setup = [null!],
			ErrorPatterns = [null!],
			Detection = [null!],
			Prompt = new PromptSpec { Modes = [null!] },
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Contains(violations, violation => violation.Path == "Setup[0]");
		Assert.Contains(violations, violation => violation.Path == "ErrorPatterns[0]");
		Assert.Contains(violations, violation => violation.Path == "Detection[0]");
		Assert.Contains(violations, violation => violation.Path == "Prompt.Modes[0]");
	}

	/// <summary>
	/// Verifies that no violation message quotes a value of the descriptor, because a pattern or a command can hold text that must not reach a log.
	/// </summary>
	[Fact]
	public void Validate_WithValuesThatAreWrong_NeverQuotesThem()
	{
		// Arrange
		PlatformDescriptor descriptor = new()
		{
			Name = "generic",
			Prompt = new PromptSpec { Pattern = PATTERN_MARKER + "(" },
			Setup = [new SetupStep { Command = PATTERN_MARKER + "\n" }],
			ErrorPatterns = [new ErrorPattern { Pattern = PATTERN_MARKER + "(", Origin = PatternOrigin.Capture, Source = PATTERN_MARKER + "\n" }],
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.NotEmpty(violations);
		Assert.DoesNotContain(violations, violation => violation.ToString().Contains(PATTERN_MARKER, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a <see langword="with"/> expression copies the descriptor and that nested parts are copied the same way, leaving the original untouched.
	/// </summary>
	[Fact]
	public void With_OnTheDescriptorAndOnANestedPart_LeavesTheOriginalUnchanged()
	{
		// Arrange
		PlatformDescriptor original = VendorDescriptors.CiscoIos();

		// Act
		PlatformDescriptor xe = original with
		{
			Name = "cisco_xe",
			TemplatePlatform = "cisco_xe",
			Commit = original.Commit with { Model = CommitModel.Immediate },
			Timing = original.Timing with { CommandSettle = TimeSpan.FromMilliseconds(50) },
		};

		// Assert
		Assert.Equal("cisco_ios", original.Name);
		Assert.Equal("cisco_xe", xe.Name);
		Assert.Equal(TimeSpan.Zero, original.Timing.CommandSettle);
		Assert.Equal(TimeSpan.FromMilliseconds(50), xe.Timing.CommandSettle);
		Assert.Same(original.Prompt, xe.Prompt);
		Assert.Empty(xe.Validate());
	}

	/// <summary>
	/// Verifies that a list assigned to a collection member is copied, so the creator cannot change a descriptor through the list it kept.
	/// </summary>
	[Fact]
	public void Collections_AreCopiedWhenAssigned()
	{
		// Arrange
		List<string> aliases = ["alias_one"];
		List<SetupStep> setup = [new SetupStep { Command = "terminal length 0", Role = SetupStepRole.Paging }];

		// Act
		PlatformDescriptor descriptor = new() { Name = "generic", Aliases = aliases, Setup = setup };
		aliases.Add("alias_two");
		setup.Clear();

		// Assert
		Assert.Equal(["alias_one"], descriptor.Aliases);
		Assert.Single(descriptor.Setup);
		Assert.Empty(descriptor.Validate());
	}

	/// <summary>
	/// Verifies the normalization done when a member is assigned: white space is trimmed from names, a null list becomes an empty one, and a null part becomes its defaults.
	/// </summary>
	[Fact]
	public void Assignment_OfNullsAndPaddedNames_IsNormalized()
	{
		// Act
		PlatformDescriptor descriptor = new()
		{
			Name = "  generic\t",
			Aliases = [" alias_one "],
			AcceptedLogins = null!,
			Setup = null!,
			ErrorPatterns = null!,
			Detection = null!,
			Terminal = null!,
			Prompt = null!,
			Commit = null!,
			Timing = null!,
		};

		// Assert
		Assert.Equal("generic", descriptor.Name);
		Assert.Equal(["alias_one"], descriptor.Aliases);
		Assert.Empty(descriptor.AcceptedLogins);
		Assert.Empty(descriptor.Setup);
		Assert.Empty(descriptor.ErrorPatterns);
		Assert.Empty(descriptor.Detection);
		Assert.Equal(new TerminalSpec(), descriptor.Terminal);
		Assert.Equal(["#", ">"], descriptor.Prompt.Terminators);
		Assert.Equal(CommitModel.None, descriptor.Commit.Model);
		Assert.Equal(new TimingSpec(), descriptor.Timing);
		Assert.Contains(descriptor.Validate(), violation => violation.Path == "AcceptedLogins");
	}

	/// <summary>
	/// Verifies that a violation formats as its path and message.
	/// </summary>
	[Fact]
	public void PlatformViolation_ToString_JoinsPathAndMessage()
	{
		// Arrange
		PlatformViolation violation = new("Prompt.Pattern", "Bad.");

		// Act
		string text = violation.ToString();

		// Assert
		Assert.Equal("Prompt.Pattern: Bad.", text);
	}
}
