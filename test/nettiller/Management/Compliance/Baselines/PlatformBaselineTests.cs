// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.NetTiller.Management.Archive;

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// What the rules of a platform must say about its two invented configurations: every rule that applies passes the hardened one and fails the weak one, and a single weakness in the hardened
/// one is found. A configuration is redacted before it is read, as the archive redacts it, so that no rule rests on a value that is masked there.
/// </summary>
/// <param name="platform">The start of the names of the fixtures.</param>
/// <param name="deviceTypes">The device types of the platform.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class PlatformBaselineTests(string platform, params string[] deviceTypes)
{
	// About fifteen rules for each platform.
	private const int FEWEST_RULES = 12;

	private const int MOST_RULES = 20;

	[Fact]
	public void Fixture_Hardened_HoldsMaskedLines()
	{
		int masked = Redacted("hardened").Split('\n').Count(static line => line.Contains(ConfigRedactor.MASK, StringComparison.Ordinal));

		Assert.True(masked >= 3, $"Only {masked} lines of the hardened configuration are masked.");
	}

	// A masked line must not leave a rule undecided, so anything but a pass is listed.
	[Fact]
	public void Evaluate_HardenedConfiguration_PassesEveryRuleThatApplies() => AssertEveryRule("hardened", ComplianceOutcome.Passed);

	[Fact]
	public void Evaluate_WeakConfiguration_FailsEveryRuleThatApplies() => AssertEveryRule("weak", ComplianceOutcome.Failed);

	/// <summary>Asserts that exactly one rule fails one change of the hardened configuration, and that no rule is left undecided.</summary>
	/// <param name="ruleId">The rule that the change is a weakness for.</param>
	/// <param name="line">The text to replace where it comes last, or an empty text to add <paramref name="replacement"/> at the end.</param>
	/// <param name="replacement">What takes its place.</param>
	protected void AssertFound(string ruleId, string line, string replacement)
	{
		string text = Changed(line, replacement);
		foreach (string deviceType in deviceTypes)
		{
			IReadOnlyList<ComplianceRuleResult> results = Applicable(deviceType, ConfigRedactor.Redact(text));

			Assert.Equal(
				[(ruleId, ComplianceOutcome.Failed)],
				results.Where(static result => result.Outcome != ComplianceOutcome.Passed).Select(static result => (result.RuleId, result.Outcome)));
		}
	}

	/// <summary>Asserts that one change of the hardened configuration leaves one rule undecided and every other one passed.</summary>
	/// <param name="ruleId">The rule that cannot tell.</param>
	/// <param name="line">The text to replace where it comes last, or an empty text to add <paramref name="replacement"/> at the end.</param>
	/// <param name="replacement">What takes its place.</param>
	protected void AssertUndecided(string ruleId, string line, string replacement)
	{
		string text = ConfigRedactor.Redact(Changed(line, replacement));
		foreach (string deviceType in deviceTypes)
		{
			Assert.Equal(
				[(ruleId, ComplianceOutcome.Error)],
				Applicable(deviceType, text).Where(static result => result.Outcome != ComplianceOutcome.Passed).Select(static result => (result.RuleId, result.Outcome)));
		}
	}

	/// <summary>Asserts that the rules take another way of writing a line of the hardened configuration.</summary>
	/// <param name="line">The text to replace where it comes last.</param>
	/// <param name="replacement">What takes its place.</param>
	protected void AssertPasses(string line, string replacement)
	{
		string text = ConfigRedactor.Redact(Changed(line, replacement));
		foreach (string deviceType in deviceTypes)
		{
			Assert.Empty(Applicable(deviceType, text).Where(static result => result.Outcome != ComplianceOutcome.Passed).Select(static result => (result.RuleId, result.Outcome)));
		}
	}

	private string Changed(string line, string replacement)
	{
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(replacement);
		string text = Read("hardened");
		if (line.Length == 0)
		{
			text += replacement + "\n";
		}
		else
		{
			int at = text.LastIndexOf(line, StringComparison.Ordinal);
			Assert.True(at >= 0, $"The hardened configuration does not hold '{line}'.");
			text = string.Concat(text.AsSpan(0, at), replacement, text.AsSpan(at + line.Length));
		}

		return text;
	}

	private static List<ComplianceRuleResult> Applicable(string deviceType, string text)
	{
		ConfigArchiveEntry entry = new()
		{
			DeviceKey = "cmdb-100",
			Name = "edge-1",
			Source = ConfigSource.Running,
			DeviceType = deviceType,
			Text = text,
			Sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))),
			CapturedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
		};

		return
		[
			.. ShippedPacks.Load()
				.SelectMany(pack => ComplianceEvaluator.Evaluate(entry, new ComplianceDeviceFacts(), pack).Results)
				.Where(static result => result.Outcome != ComplianceOutcome.NotApplicable),
		];
	}

	private void AssertEveryRule(string strength, ComplianceOutcome expected)
	{
		string text = Redacted(strength);
		foreach (string deviceType in deviceTypes)
		{
			List<ComplianceRuleResult> results = Applicable(deviceType, text);

			Assert.InRange(results.Count, FEWEST_RULES, MOST_RULES);
			Assert.Empty(results.Where(result => result.Outcome != expected).Select(static result => (result.RuleId, result.Outcome)));
		}
	}

	private string Read(string strength) =>
		File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", platform + "-" + strength + ".cfg")).ReplaceLineEndings("\n");

	private string Redacted(string strength) => ConfigRedactor.Redact(Read(strength));
}
