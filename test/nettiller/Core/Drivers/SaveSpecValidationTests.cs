// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the validation of the save part of a platform description: every rule of <see cref="SaveSpec"/> fires on its own member and with its own sentence, and a part that
/// keeps the rules is not reported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SaveSpecValidationTests
{
	private const string CONFIRMATION_WITHOUT_QUESTION = "A confirmation response or question without a confirmation.";

	private const string LEAVES_ONLY_CONFIGURATION = "Only a save that runs in a configuration mode can leave it.";

	private const string UNKNOWN_MODE = "The mode must be a known mode.";

	/// <summary>A save with nothing but its command; each row below changes one thing about it.</summary>
	private static readonly SaveSpec _save = new() { Command = "write memory" };

	private static readonly Dictionary<string, (SaveSpec Spec, string Path, string Message)> _broken = new(StringComparer.Ordinal)
	{
		["runs-in-undefined-mode"] = (_save with { RunsIn = (PlatformMode)99 }, "Save.RunsIn", UNKNOWN_MODE),
		["runs-in-unknown-mode"] = (_save with { RunsIn = PlatformMode.Unknown }, "Save.RunsIn", UNKNOWN_MODE),
		["confirm-response-without-confirm"] = (_save with { ConfirmResponse = "y" }, "Save.ConfirmResponse", CONFIRMATION_WITHOUT_QUESTION),
		["confirm-pattern-without-confirm"] = (_save with { ConfirmPattern = "Overwrite" }, "Save.ConfirmResponse", CONFIRMATION_WITHOUT_QUESTION),
		["confirm-without-pattern"] = (_save with { Confirm = true }, "Save.ConfirmPattern", "A confirmation needs the pattern that recognizes its question."),
		["leaves-mode-without-runs-in"] = (_save with { LeavesMode = true }, "Save.LeavesMode", LEAVES_ONLY_CONFIGURATION),
		["leaves-mode-in-enable-mode"] = (_save with { RunsIn = PlatformMode.Enable, LeavesMode = true }, "Save.LeavesMode", LEAVES_ONLY_CONFIGURATION),
		["leaves-mode-in-user-mode"] = (_save with { RunsIn = PlatformMode.User, LeavesMode = true }, "Save.LeavesMode", LEAVES_ONLY_CONFIGURATION),
	};

	private static readonly Dictionary<string, SaveSpec> _valid = new(StringComparer.Ordinal)
	{
		["command-only"] = _save,
		["runs-in-enable-mode"] = _save with { RunsIn = PlatformMode.Enable },
		["runs-in-config-mode-and-leaves-it"] = _save with { RunsIn = PlatformMode.Config, LeavesMode = true },
		["runs-in-candidate-mode-and-leaves-it"] = _save with { RunsIn = PlatformMode.Candidate, LeavesMode = true },
		["confirm-with-pattern-and-default-response"] = _save with { Confirm = true, ConfirmPattern = "Overwrite" },
		["confirm-with-pattern-and-response"] = _save with { Confirm = true, ConfirmPattern = "Overwrite", ConfirmResponse = "y" },
	};

	/// <summary>Gets the name of every rule row; a row that is added to the table is run without a second list.</summary>
	public static TheoryData<string> BrokenRows => [.. _broken.Keys];

	/// <summary>Gets the name of every part that keeps the rules.</summary>
	public static TheoryData<string> ValidRows => [.. _valid.Keys];

	private static List<PlatformViolation> Validate(SaveSpec spec)
	{
		List<PlatformViolation> violations = [];
		spec.Validate("Save", violations);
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
		(SaveSpec spec, string path, string message) = _broken[row];

		// Act
		List<PlatformViolation> violations = Validate(spec);

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.Path);
		Assert.Equal(message, violation.Message);
	}

	/// <summary>
	/// Verifies that a part that keeps every rule is not reported, so a rule cannot fire on a combination the platforms legitimately use.
	/// </summary>
	/// <param name="row">The name of the row.</param>
	[Theory]
	[MemberData(nameof(ValidRows))]
	public void Validate_WithAPartThatKeepsTheRules_FindsNoProblem(string row)
	{
		// Act
		List<PlatformViolation> violations = Validate(_valid[row]);

		// Assert
		Assert.Empty(violations);
	}
}
