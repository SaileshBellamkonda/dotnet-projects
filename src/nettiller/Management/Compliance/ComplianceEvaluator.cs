// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Checks an archived configuration against a rule pack.
/// </summary>
/// <remarks>
/// <para>
/// The text is redacted again, and read as lines and blocks: a block is made by indentation or by braces. Comments, the text of a banner, the body of an IOS
/// macro, the lines of a quoted value after its first one, and what Junos holds as <c>inactive:</c> or deactivates are no configuration. A check searches every line of the configuration, at any depth; the checks of a section search the block
/// of each line that matches its parent. A literal matches from the start of a line, its indentation removed, in whole words.
/// </para>
/// <para>
/// An <c>ordered</c> check asks that its lines are found one after the other, and that no line of a later step stands before the lines of the earlier ones.
/// </para>
/// <para>
/// <b>What is never a pass.</b> A rule that applies gives <see cref="ComplianceOutcome.Error"/> when the device type is not one that the built-in redaction rules
/// cover, patterns named by a host included, when the text holds no line that says anything, is past a cap of the parser, or has a banner, a comment or a quoted
/// value without a certain end. It gives an error as well when it would pass although a masked value could hold what decides it, or when a line that it asks for
/// is not found and a masked value could hold it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class ComplianceEvaluator
{
	internal const int MAX_EVIDENCE_LINES = 20;

	internal const int MAX_EVIDENCE_LINE_LENGTH = 512;

	/// <summary>Gives the result of every rule of a pack for one configuration. It reads its arguments only, so the same inputs give the same results.</summary>
	/// <param name="entry">The archived configuration, redacted and normalized.</param>
	/// <param name="deviceFacts">What is known about the device.</param>
	/// <param name="pack">The rules.</param>
	/// <returns>One result for each rule. A rule that cannot be decided gives <see cref="ComplianceOutcome.Error"/> and never a pass.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <remarks>The evidence of a result is at most 20 lines of at most 512 characters each, as the redacted configuration holds them.</remarks>
	public static ComplianceDeviceReport Evaluate(ConfigArchiveEntry entry, ComplianceDeviceFacts deviceFacts, ComplianceRulePack pack)
	{
		ArgumentNullException.ThrowIfNull(entry);
		ArgumentNullException.ThrowIfNull(deviceFacts);
		ArgumentNullException.ThrowIfNull(pack);

		EvaluatedConfiguration? configuration = ConfigPlatforms.IsKnown(entry.DeviceType) ? EvaluatedConfiguration.Read(entry.Text, entry.DeviceType) : null;

		Dictionary<string, string> read = new(StringComparer.Ordinal);
		foreach (string key in (string[])[ComplianceAppliesTo.ROLE_ATTRIBUTE, ComplianceAppliesTo.SITE_ATTRIBUTE, ComplianceAppliesTo.TAGS_ATTRIBUTE])
		{
			if (deviceFacts.Attributes.TryGetValue(key, out string? value))
			{
				read[key] = value;
			}
		}

		return new ComplianceDeviceReport
		{
			DeviceKey = entry.DeviceKey,
			Name = entry.Name,
			DeviceType = entry.DeviceType,
			// A hash without a key would let a reader of the report test guesses of what redaction took out.
			ConfigHash = entry.IsKeyedHash ? entry.Sha256 : string.Empty,
			PackId = pack.Id,
			PackVersion = pack.Version,
			PackSha256 = pack.Sha256,
			Attributes = read,
			Results = pack.Rules.Select(rule => Result(rule, entry, deviceFacts, configuration)).ToList().AsReadOnly(),
		};
	}

	/// <summary>Evaluates the rules of a pack over an archived version, and records the id of the version in the report.</summary>
	/// <param name="version">The archived version.</param>
	/// <param name="deviceFacts">What is known about the device.</param>
	/// <param name="pack">The rule pack.</param>
	/// <returns>One result for each rule of the pack.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static ComplianceDeviceReport Evaluate(ConfigArchiveVersion version, ComplianceDeviceFacts deviceFacts, ComplianceRulePack pack)
	{
		ArgumentNullException.ThrowIfNull(version);

		return Evaluate(version.Entry, deviceFacts, pack) with { ArchiveVersionId = version.VersionId };
	}

	private static ComplianceRuleResult Result(ComplianceRule rule, ConfigArchiveEntry entry, ComplianceDeviceFacts facts, EvaluatedConfiguration? configuration)
	{
		if (!rule.AppliesTo.Selects(entry.DeviceType, entry.DeviceKey, facts.Attributes))
		{
			return new ComplianceRuleResult { RuleId = rule.Id, Severity = rule.Severity, Outcome = ComplianceOutcome.NotApplicable };
		}

		if (configuration is null)
		{
			return new ComplianceRuleResult { RuleId = rule.Id, Severity = rule.Severity, Outcome = ComplianceOutcome.Error };
		}

		CheckResult result = new CheckRunner(configuration).Run(rule.Check, 0, configuration.Lines.Count);

		return new ComplianceRuleResult
		{
			RuleId = rule.Id,
			Severity = rule.Severity,
			Outcome = result.Outcome,
			Evidence = result.Lines
				.Select(index => Evidence(configuration, configuration.Lines[index]))
				.ToList()
				.AsReadOnly(),
		};
	}

	private static ComplianceEvidence Evidence(EvaluatedConfiguration configuration, EvaluatedLine line)
	{
		string written = configuration.AsWritten(line);
		return new ComplianceEvidence
		{
			LineNumber = line.Number,
			Line = written.Length > MAX_EVIDENCE_LINE_LENGTH ? written[..MAX_EVIDENCE_LINE_LENGTH] : written,
		};
	}
}
