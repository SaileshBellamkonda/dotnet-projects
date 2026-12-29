// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Characterization of the position at which a stateful secret-line rule runs. The two stateful rules that the redactor carries itself are rewritten here as contributed rules (<see cref="StatefulSecretLineRule"/>), the copies of the
/// redactor are switched off, and the redaction of the corpus and of lines written to make the neighbouring rules interact is compared with the redaction that has the rules built in. The built-in rules run before and after the rule that masks
/// an indented key line; contributed rules run after it. The tests show that this difference changes nothing (the anchors of the rules at the three positions cannot match one line), and that the position relative to the other built-in rules
/// does matter (a contributed rule that ran before them would leak a secret).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigStatefulRelocationTests
{
	private const string COMMUNITY_BLOCK_TRIGGER = "config system snmp community";

	/// <summary>Gets the names of the samples of the redaction corpus, for theory data.</summary>
	public static TheoryData<string> CorpusNames => [.. ConfigRedactorCorpus.Names];

	private static string Baseline(string text) => ConfigRedactor.Redact(text);

	private static string Relocated(string text, bool blockRuleFirst) => ConfigRedactor.RedactWith(
		text,
		extras: [],
		blockRuleFirst ? [BlockRule, TrapRule] : [TrapRule, BlockRule],
		builtInStatefulRules: false);

	private static StatefulSecretLineRule BlockRule { get; } = new("relocated-block-rule", static () => new CommunityBlockScan());

	private static StatefulSecretLineRule TrapRule { get; } = new("relocated-trap-rule", static () => new TrapTargetScan());

	#region The corpus

	/// <summary>
	/// Verifies that the redaction of every sample of the redaction corpus is the same whether the two stateful rules are built in or contributed, in either order of the two rules.
	/// </summary>
	/// <param name="name">The name of the sample.</param>
	[Theory]
	[MemberData(nameof(CorpusNames))]
	public void Redact_OfTheRedactionCorpus_IsTheSameWithTheStatefulRulesContributed(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		string text = ConfigRedactorCorpus.Get(name).Text;

		// Act
		string baseline = Baseline(text);

		// Assert
		Assert.Equal(baseline, Relocated(text, blockRuleFirst: true));
		Assert.Equal(baseline, Relocated(text, blockRuleFirst: false));
	}

	#endregion

	#region Lines that make the neighbouring rules interact

	/// <summary>
	/// Verifies, with fixed expected text, that the redaction with the rules built in and the redaction with them contributed are both the expected one, on lines written to interact with the rules between the old positions: an indented key
	/// line right after the trigger of the block rule, a key line before the community line of the trap-target block, a block that has ended, a line with a secret keyword where the block rule must run after the generic rules, and a
	/// community line outside a trap-target block.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The redacted text.</param>
	[Theory]
	[InlineData("config system snmp community\n    key abc123def\n    edit 1\n        set name \"pubcomm\"\n    next\nend", "config system snmp community\n    key <redacted>\n    edit 1\n        set name <redacted>\n    next\nend")]
	[InlineData("trap-target 10.0.0.1 {\n    key abc123\n    community xyz789\n}", "trap-target 10.0.0.1 {\n    key <redacted>\n    community <redacted>\n}")]
	[InlineData("config system snmp community\n    edit 1\n        set name \"pubcomm\"\nend\nconfig system global\n    set name \"hostname1\"", "config system snmp community\n    edit 1\n        set name <redacted>\nend\nconfig system global\n    set name \"hostname1\"")]
	[InlineData("config system snmp community\n    edit 1\n        set name password 0 hunter2\n    next\nend", "config system snmp community\n    edit 1\n        set name <redacted> 0 <redacted>\n    next\nend")]
	[InlineData("route-map RM {\n    community 65000:100\n}\ntrap-target 10.0.0.1 {\n    community xyz789\n}\n    community 65000:200", "route-map RM {\n    community 65000:100\n}\ntrap-target 10.0.0.1 {\n    community <redacted>\n}\n    community 65000:200")]
	public void Redact_OnLinesThatMakeTheNeighbouringRulesInteract_IsTheExpectedTextWhereverTheRulesRun(string text, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		string builtIn = Baseline(text);
		string contributed = Relocated(text, blockRuleFirst: true);
		string contributedReversed = Relocated(text, blockRuleFirst: false);

		// Assert
		Assert.Equal(expected, builtIn);
		Assert.Equal(expected, contributed);
		Assert.Equal(expected, contributedReversed);
	}

	/// <summary>
	/// Verifies that switching the built-in copies off and contributing nothing leaves the lines of the two rules as the device printed them, so that the comparisons above are not between two redactions that both applied the built-in rules.
	/// </summary>
	[Fact]
	public void Redact_WithTheBuiltInStatefulRulesOffAndNothingContributed_LeavesTheirLinesUnmasked()
	{
		// Arrange
		const string Text = "config system snmp community\n    edit 1\n        set name \"pubcomm\"\nend\ntrap-target 10.0.0.1 {\n    community xyz789\n}";

		// Act
		string redacted = ConfigRedactor.RedactWith(Text, extras: [], statefulRules: null, builtInStatefulRules: false);

		// Assert
		Assert.Equal(Text, redacted);
	}

	#endregion

	// The rule that the redactor carries for the block that the trigger line opens, written as a contributed rule: the state is the indentation of the open trigger, which the first later line indented no deeper closes, and the rule
	// masks the name field of a line while it is open.
	private sealed class CommunityBlockScan : IStatefulSecretLineScan
	{
		private int _headerIndent = -1;

		public void Observe(string line, int indent)
		{
			if (_headerIndent >= 0 && indent <= _headerIndent)
			{
				_headerIndent = -1;
			}

			if (line.AsSpan().Trim().Equals(COMMUNITY_BLOCK_TRIGGER, StringComparison.OrdinalIgnoreCase))
			{
				_headerIndent = indent;
			}
		}

		public string Redact(string line, int indent) => _headerIndent >= 0 ? MaskSecretGroup(BuiltInRedactionRules.FortiOsSnmpCommunityName, line) : line;
	}

	// The rule that the redactor carries for the brace block that a header line opens, written as a contributed rule: the state is the indentation of the open header, and the rule masks the community of a line deeper than the header.
	private sealed class TrapTargetScan : IStatefulSecretLineScan
	{
		private int _headerIndent = -1;

		public void Observe(string line, int indent)
		{
			if (_headerIndent >= 0 && indent <= _headerIndent)
			{
				_headerIndent = -1;
			}

			ReadOnlySpan<char> trimmed = line.AsSpan().Trim();
			if (trimmed.StartsWith("trap-target ", StringComparison.OrdinalIgnoreCase) && trimmed[^1] == '{')
			{
				_headerIndent = indent;
			}
		}

		public string Redact(string line, int indent) => _headerIndent >= 0 && indent > _headerIndent ? MaskSecretGroup(BuiltInRedactionRules.VyosTrapTargetCommunity, line) : line;
	}

	// What the redactor does with a rule of a family: skip the line unless it holds one of the gates of the rule, then replace each non-empty capture of the group secret that is not the mask or the mask a device prints itself.
	private static string MaskSecretGroup(RedactionRule rule, string line)
	{
		bool gated = false;
		foreach (string gate in rule.Gates)
		{
			if (line.AsSpan().Contains(gate, StringComparison.OrdinalIgnoreCase))
			{
				gated = true;
				break;
			}
		}

		if (!gated)
		{
			return line;
		}

		StringBuilder? builder = null;
		int copied = 0;
		for (Match match = rule.Regex.Match(line); match.Success; match = match.NextMatch())
		{
			foreach (Capture capture in match.Groups["secret"].Captures)
			{
				if (capture.Length == 0 || capture.ValueSpan.SequenceEqual(ConfigRedactor.MASK) || (capture.Length >= 8 && capture.ValueSpan.IndexOfAnyExcept('*') < 0))
				{
					continue;
				}

				builder ??= new StringBuilder();
				_ = builder.Append(line, copied, capture.Index - copied).Append(ConfigRedactor.MASK);
				copied = capture.Index + capture.Length;
			}
		}

		return builder is null ? line : builder.Append(line, copied, line.Length - copied).ToString();
	}
}
