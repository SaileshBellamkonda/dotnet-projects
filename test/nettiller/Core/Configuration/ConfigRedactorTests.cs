// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Unit and property tests for <see cref="ConfigRedactor"/>: every secret of a corpus of realistic configurations is
/// removed, nothing else changes, redaction is idempotent, and hostile input cannot hang it or slip through.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the property tests reproducible; nothing here is security related.")]
public sealed partial class ConfigRedactorTests
{
	/// <summary>Gets the corpus sample names as theory data.</summary>
	public static TheoryData<string> SampleNames { get; } = [.. ConfigRedactorCorpus.Names];

	private static string[] Lines(string text) => text.Split('\n');

	private static bool ContainsAnySecret(string line, string[] secrets) => secrets.Any(secret => line.Contains(secret, StringComparison.Ordinal));

	#region Corpus properties

	/// <summary>
	/// Verifies the corpus itself: every listed secret really occurs in its sample (a typo would make the leak tests vacuous).
	/// </summary>
	[Theory]
	[MemberData(nameof(SampleNames))]
	public void Corpus_EverySecretOccursInItsSample(string name)
	{
		// Arrange
		ConfigRedactorCorpus.Sample sample = ConfigRedactorCorpus.Get(name);

		// Act
		string[] missing = [.. sample.Secrets.Where(secret => !sample.Text.Contains(secret, StringComparison.Ordinal))];

		// Assert
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies that no secret of the corpus survives redaction, and that redaction is not merely cosmetic.
	/// </summary>
	[Theory]
	[MemberData(nameof(SampleNames))]
	public void Redact_CorpusSample_RemovesEverySecret(string name)
	{
		// Arrange
		ConfigRedactorCorpus.Sample sample = ConfigRedactorCorpus.Get(name);

		// Act
		string redacted = ConfigRedactor.Redact(sample.Text);

		// Assert
		string[] leaked = [.. sample.Secrets.Where(secret => redacted.Contains(secret, StringComparison.Ordinal))];
		Assert.Empty(leaked);
		Assert.Contains(ConfigRedactor.MASK, redacted, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the redacted text has the same number of lines and that only lines that carry a secret changed.
	/// </summary>
	[Theory]
	[MemberData(nameof(SampleNames))]
	public void Redact_CorpusSample_ChangesOnlySecretBearingLines(string name)
	{
		// Arrange
		ConfigRedactorCorpus.Sample sample = ConfigRedactorCorpus.Get(name);

		// Act
		string[] before = Lines(sample.Text);
		string[] after = Lines(ConfigRedactor.Redact(sample.Text));

		// Assert
		Assert.Equal(before.Length, after.Length);
		for (int i = 0; i < before.Length; i++)
		{
			bool carriesSecret = ContainsAnySecret(before[i], sample.Secrets);
			if (carriesSecret)
			{
				Assert.NotEqual(before[i], after[i]);
			}
			else
			{
				Assert.Equal(before[i], after[i]);
			}
		}
	}

	/// <summary>
	/// Verifies that redacting redacted text returns it unchanged.
	/// </summary>
	[Theory]
	[MemberData(nameof(SampleNames))]
	public void Redact_CorpusSample_IsIdempotent(string name)
	{
		// Arrange
		string once = ConfigRedactor.Redact(ConfigRedactorCorpus.Get(name).Text);

		// Act
		string twice = ConfigRedactor.Redact(once);

		// Assert
		Assert.Equal(once, twice);
	}

	/// <summary>
	/// Verifies that CRLF line endings are preserved and the result equals the LF result apart from the terminators.
	/// </summary>
	[Theory]
	[MemberData(nameof(SampleNames))]
	public void Redact_CorpusSampleWithCrLf_PreservesLineEndings(string name)
	{
		// Arrange
		string lf = ConfigRedactorCorpus.Get(name).Text;
		string crlf = lf.Replace("\n", "\r\n", StringComparison.Ordinal);

		// Act
		string redactedLf = ConfigRedactor.Redact(lf);
		string redactedCrlf = ConfigRedactor.Redact(crlf);

		// Assert
		Assert.Equal(redactedLf.Replace("\n", "\r\n", StringComparison.Ordinal), redactedCrlf);
	}

	/// <summary>
	/// Verifies that every built-in rule is exercised by the corpus, so a rule cannot be added without a realistic test line.
	/// </summary>
	[Fact]
	public void Corpus_ExercisesEveryBuiltInRule()
	{
		// Arrange
		string[] lines = [.. ConfigRedactorCorpus.All.SelectMany(static sample => Lines(sample.Text))];
		RedactionRule[] rules = [.. BuiltInRedactionRules.All, BuiltInRedactionRules.FortiOsSnmpCommunityName, BuiltInRedactionRules.IndentedKey, BuiltInRedactionRules.VyosTrapTargetCommunity, BuiltInRedactionRules.HsrpGroupAuthentication, BuiltInRedactionRules.JunosSnmpBareName];

		// Act
		string[] unexercised = [.. rules.Where(rule => !lines.Any(line => Matches(rule, line))).Select(static rule => rule.Id)];

		// Assert
		Assert.Empty(unexercised);

		static bool Matches(RedactionRule rule, string line)
		{
			Match match = rule.Regex.Match(line);
			return match.Success && match.Groups["secret"].Captures.Any(static capture => capture.Length > 0 && capture.Value != ConfigRedactor.MASK);
		}
	}

	/// <summary>
	/// Verifies that no rule is silently switched off: whenever a rule's expression captures a secret on a corpus line, the line
	/// contains one of the rule's gate words (a rule whose gates never appear in what it matches would never run).
	/// </summary>
	[Fact]
	public void Corpus_EveryRuleMatchIsReachableThroughItsGates()
	{
		// Arrange
		string[] lines = [.. ConfigRedactorCorpus.All.SelectMany(static sample => Lines(sample.Text))];
		RedactionRule[] rules = [.. BuiltInRedactionRules.All, BuiltInRedactionRules.FortiOsSnmpCommunityName, BuiltInRedactionRules.IndentedKey, BuiltInRedactionRules.VyosTrapTargetCommunity, BuiltInRedactionRules.HsrpGroupAuthentication, BuiltInRedactionRules.JunosSnmpBareName];

		// Act
		string[] unreachable =
		[
			.. rules.SelectMany(
				rule => lines
					.Where(line => CapturesSecret(rule, line) && !rule.Gates.Any(gate => line.Contains(gate, StringComparison.OrdinalIgnoreCase)))
					.Select(line => $"{rule.Id}: {line}")),
		];

		// Assert
		Assert.Empty(unreachable);

		static bool CapturesSecret(RedactionRule rule, string line) =>
			rule.Regex.Matches(line).Any(static match => match.Groups["secret"].Captures.Any(static capture => capture.Length > 0 && capture.Value != ConfigRedactor.MASK));
	}

	/// <summary>
	/// Verifies that rule identifiers are unique, described, culture invariant, and time bounded.
	/// </summary>
	[Fact]
	public void BuiltInRules_HaveUniqueIdsCoverageTextAndBoundedExpressions()
	{
		// Arrange
		RedactionRule[] rules = [.. BuiltInRedactionRules.All, BuiltInRedactionRules.FortiOsSnmpCommunityName, BuiltInRedactionRules.IndentedKey, BuiltInRedactionRules.VyosTrapTargetCommunity, BuiltInRedactionRules.HsrpGroupAuthentication, BuiltInRedactionRules.JunosSnmpBareName];

		// Act
		int distinct = rules.Select(static rule => rule.Id).Distinct(StringComparer.Ordinal).Count();

		// Assert
		Assert.Equal(rules.Length, distinct);
		Assert.All(rules, static rule =>
		{
			Assert.False(string.IsNullOrWhiteSpace(rule.Coverage));
			Assert.NotEmpty(rule.Gates);
			Assert.NotEqual(Regex.InfiniteMatchTimeout, rule.Regex.MatchTimeout);
			Assert.True(rule.Regex.Options.HasFlag(RegexOptions.CultureInvariant));
			Assert.True(rule.Regex.GroupNumberFromName("secret") >= 0);
		});
	}

	#endregion
}
