// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the rules that the smaller parts of a platform description enforce on themselves (the configuration mode, the prompt, an error pattern, a setup step, the timing, the terminal and a
/// commit question): each rule fires on its own member and with its own sentence, and a part that keeps the rules is not reported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DescriptorPartValidationTests
{
	private const string LOGIN_SUFFIX_RULE = "The login name suffix must start with a plus sign and hold no white space.";

	private const string REFUSAL_TOGETHER = "The refusal pattern and the refusal command are set together or not at all.";

	private const string ENABLE_MODE_WITHOUT_COMMANDS = "A configuration mode that is the privileged mode has no commands of its own: the enable steps enter and leave it.";

	private static readonly Dictionary<string, (Func<List<PlatformViolation>> Run, string Path, string Message)> _broken = new(StringComparer.Ordinal)
	{
		["config-privileged-mode-with-enter-command"] = (static () => Run(new ConfigSpec { IsEnableMode = true, EnterCommand = "configure terminal" }), "Config", ENABLE_MODE_WITHOUT_COMMANDS),
		["config-privileged-mode-with-exit-command"] = (static () => Run(new ConfigSpec { IsEnableMode = true, ExitCommand = "end" }), "Config", ENABLE_MODE_WITHOUT_COMMANDS),
		["config-refusal-pattern-without-command"] = (
			static () => Run(new ConfigSpec { EnterCommand = "configure", ExitCommand = "exit", ExitRefusalPattern = "Uncommitted changes" }),
			"Config",
			REFUSAL_TOGETHER),
		["config-refusal-command-without-pattern"] = (
			static () => Run(new ConfigSpec { EnterCommand = "configure", ExitCommand = "exit", ExitRefusalCommand = "abort" }),
			"Config",
			REFUSAL_TOGETHER),
		["prompt-terminator-listed-twice"] = (static () => Run(new PromptSpec { Terminators = ["#", "#"] }), "Prompt.Terminators[1]", "A terminator must not be listed twice."),
		["prompt-base-length-zero"] = (static () => Run(new PromptSpec { BasePromptMaxLength = 0 }), "Prompt.BasePromptMaxLength", "The length must be positive."),
		["error-pattern-undefined-scope"] = (
			static () => Run(new ErrorPattern { Pattern = "^% Error", Origin = PatternOrigin.Capture, Source = "a capture", Scope = (ErrorScope)99 }),
			"ErrorPatterns[0].Scope",
			"The scope is not a defined scope."),
		["error-pattern-undefined-origin"] = (
			static () => Run(new ErrorPattern { Pattern = "^% Error", Source = "a capture", Origin = (PatternOrigin)99 }),
			"ErrorPatterns[0].Origin",
			"The origin is not a defined origin."),
		["setup-step-undefined-role"] = (static () => Run(new SetupStep { Command = "terminal length 0", Role = (SetupStepRole)99 }), "Setup[0].Role", "The role is not a defined role."),
		["timing-piece-wait-longer-than-total-wait"] = (
			static () => Run(new TimingSpec { PromptPieceWait = TimeSpan.FromSeconds(3), PromptTotalWait = TimeSpan.FromSeconds(2) }),
			"Timing.PromptTotalWait",
			"The total wait must not be shorter than PromptPieceWait."),
		["terminal-login-suffix-without-plus"] = (static () => Run(new TerminalSpec { LoginNameSuffix = "ct" }), "Terminal.LoginNameSuffix", LOGIN_SUFFIX_RULE),
		["terminal-login-suffix-with-white-space"] = (static () => Run(new TerminalSpec { LoginNameSuffix = "+c t" }), "Terminal.LoginNameSuffix", LOGIN_SUFFIX_RULE),
		["terminal-login-suffix-with-control-character"] = (static () => Run(new TerminalSpec { LoginNameSuffix = "+ct\u0001" }), "Terminal.LoginNameSuffix", LOGIN_SUFFIX_RULE),
		["commit-question-without-answer"] = (
			static () => Run(new CommitQuestion { Pattern = "Proceed", Answer = null! }),
			"Commit.Questions[0].Answer",
			"An answer is required; the empty text types the Enter key."),
	};

	private static readonly Dictionary<string, Func<List<PlatformViolation>>> _valid = new(StringComparer.Ordinal)
	{
		["config-with-refusal-pattern-and-command"] = static () => Run(new ConfigSpec { EnterCommand = "configure", ExitCommand = "exit", ExitRefusalPattern = "Uncommitted changes", ExitRefusalCommand = "abort" }),
		["config-privileged-mode-without-commands"] = static () => Run(new ConfigSpec { IsEnableMode = true }),
		["prompt-terminators-listed-once"] = static () => Run(new PromptSpec { Terminators = ["#", ">"] }),
		["prompt-base-length-one"] = static () => Run(new PromptSpec { BasePromptMaxLength = 1 }),
		["timing-piece-wait-equal-to-total-wait"] = static () => Run(new TimingSpec { PromptPieceWait = TimeSpan.FromSeconds(2), PromptTotalWait = TimeSpan.FromSeconds(2) }),
		["terminal-login-suffix-with-plus"] = static () => Run(new TerminalSpec { LoginNameSuffix = "+ct" }),
		["commit-question-with-empty-answer"] = static () => Run(new CommitQuestion { Pattern = "Proceed", Answer = string.Empty }),
	};

	/// <summary>Gets the name of every rule row; a row that is added to the table is run without a second list.</summary>
	public static TheoryData<string> BrokenRows => [.. _broken.Keys];

	/// <summary>Gets the name of every part that keeps the rules.</summary>
	public static TheoryData<string> ValidRows => [.. _valid.Keys];

	private static List<PlatformViolation> Run(ConfigSpec spec)
	{
		List<PlatformViolation> violations = [];
		spec.Validate("Config", violations);
		return violations;
	}

	private static List<PlatformViolation> Run(PromptSpec spec)
	{
		List<PlatformViolation> violations = [];
		spec.Validate("Prompt", violations);
		return violations;
	}

	private static List<PlatformViolation> Run(ErrorPattern pattern)
	{
		List<PlatformViolation> violations = [];
		pattern.Validate("ErrorPatterns[0]", violations);
		return violations;
	}

	private static List<PlatformViolation> Run(SetupStep step)
	{
		List<PlatformViolation> violations = [];
		step.Validate("Setup[0]", violations);
		return violations;
	}

	private static List<PlatformViolation> Run(TimingSpec spec)
	{
		List<PlatformViolation> violations = [];
		spec.Validate("Timing", violations);
		return violations;
	}

	private static List<PlatformViolation> Run(TerminalSpec spec)
	{
		List<PlatformViolation> violations = [];
		spec.Validate("Terminal", violations);
		return violations;
	}

	private static List<PlatformViolation> Run(CommitQuestion question)
	{
		List<PlatformViolation> violations = [];
		question.Validate("Commit.Questions[0]", violations);
		return violations;
	}

	/// <summary>
	/// Verifies that a part which breaks exactly one rule is reported once, at the member of the rule and with the sentence of the rule.
	/// </summary>
	/// <param name="row">The name of the row.</param>
	[Theory]
	[MemberData(nameof(BrokenRows))]
	public void Validate_WithOneBrokenRule_ReportsThatRuleOnce(string row)
	{
		// Arrange
		(Func<List<PlatformViolation>> run, string path, string message) = _broken[row];

		// Act
		List<PlatformViolation> violations = run();

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.Path);
		Assert.Equal(message, violation.Message);
	}

	/// <summary>
	/// Verifies that a part that keeps every rule is not reported, so a rule cannot fire on the boundary of what it allows.
	/// </summary>
	/// <param name="row">The name of the row.</param>
	[Theory]
	[MemberData(nameof(ValidRows))]
	public void Validate_WithAPartThatKeepsTheRules_FindsNoProblem(string row)
	{
		// Act
		List<PlatformViolation> violations = _valid[row]();

		// Assert
		Assert.Empty(violations);
	}
}
