// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the redaction rule <c>panos.ike-psk</c>, which masks the pre-shared key of a PAN-OS IKE gateway in the flat <c>set</c> form (<c>set network ike gateway NAME authentication pre-shared-key key VALUE</c>) and
/// nothing else on the line. The curly-brace form and the XML form of the same key belong to other rules, and so do the Cisco and ASA forms; this rule must not match them.
/// </summary>
/// <remarks>
/// The first lines are the ones of the PAN-OS documents and knowledge-base pages that print the command; the others are built from the grammar (a gateway name of one or two words, a Panorama template prefix, a
/// value with blanks, a quoted value). Every value is made up.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PanOsIkePskRuleTests
{
	private const string RULE_ID = "panos.ike-psk";

	private static RedactionRule Rule() => BuiltInRedactionRules.All.Single(static rule => rule.Id == RULE_ID);

	#region Positive lines

	/// <summary>
	/// Verifies, for each flat <c>set</c> line with a pre-shared key, that the expression of the rule captures the key in the group named <c>secret</c>, at the place where the mask goes, that the line holds a gate word
	/// of the rule, and that the redactor returns the line with only the key replaced by the mask: the words of the command, the gateway name and a quote around the value stay. Redacting the result again changes
	/// nothing.
	/// </summary>
	/// <param name="line">The line with the pre-shared key.</param>
	/// <param name="secret">The text that must be masked.</param>
	/// <param name="expected">The line after redaction.</param>
	[Theory]
	// The shape of the command: gateway name, then authentication pre-shared-key key, then the value.
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key SetFormPsk1", "SetFormPsk1", "set network ike gateway gw1 authentication pre-shared-key key <redacted>")]
	// PAN-OS knowledge-base page and the Google Cloud interoperability guide: a prompt in front, a placeholder or a clear value, a gateway name of two words.
	[InlineData("admin@PA-3020# set network ike gateway gcp-ike authentication pre-shared-key key <omitted>", "<omitted>", "admin@PA-3020# set network ike gateway gcp-ike authentication pre-shared-key key <redacted>")]
	[InlineData("# set network ike gateway NewYork VPN authentication pre-shared-key key paloalto", "paloalto", "# set network ike gateway NewYork VPN authentication pre-shared-key key <redacted>")]
	// Built from the grammar: an encrypted-looking token, a clear value on an IKEv2 gateway, a quoted value, a gateway named like a keyword, a Panorama template path.
	[InlineData("set network ike gateway site-a authentication pre-shared-key key -AQ==c3ludGhldGljZGVtb2tleTE=U3ludGhldGljQmxvYk9ubHk=", "-AQ==c3ludGhldGljZGVtb2tleTE=U3ludGhldGljQmxvYk9ubHk=", "set network ike gateway site-a authentication pre-shared-key key <redacted>")]
	[InlineData("set network ike gateway site-e authentication pre-shared-key key -AQ==c3ludGgr/ZGVtbytrZXk=U3ludGhldGljL1BsdXMr/w==", "-AQ==c3ludGgr/ZGVtbytrZXk=U3ludGhldGljL1BsdXMr/w==", "set network ike gateway site-e authentication pre-shared-key key <redacted>")]
	[InlineData("set network ike gateway site-b authentication pre-shared-key key N0tARealKey!", "N0tARealKey!", "set network ike gateway site-b authentication pre-shared-key key <redacted>")]
	[InlineData("set network ike gateway site-c authentication pre-shared-key key \"correct horse battery\"", "correct horse battery", "set network ike gateway site-c authentication pre-shared-key key \"<redacted>\"")]
	[InlineData("set network ike gateway site-c authentication pre-shared-key key \"a;b} c{d\"", "a;b} c{d", "set network ike gateway site-c authentication pre-shared-key key \"<redacted>\"")]
	[InlineData("set network ike gateway key authentication pre-shared-key key Sw0rdfish", "Sw0rdfish", "set network ike gateway key authentication pre-shared-key key <redacted>")]
	[InlineData("set network ike gateway authentication authentication pre-shared-key key Gw4uth1", "Gw4uth1", "set network ike gateway authentication authentication pre-shared-key key <redacted>")]
	[InlineData("set template T1 config devices localhost.localdomain network ike gateway gw1 authentication pre-shared-key key Pa55-Demo", "Pa55-Demo", "set template T1 config devices localhost.localdomain network ike gateway gw1 authentication pre-shared-key key <redacted>")]
	[InlineData("set authentication pre-shared-key key EditCtxPsk1", "EditCtxPsk1", "set authentication pre-shared-key key <redacted>")]
	[InlineData("admin@PA-3020(active)# set network ike gateway gw1 authentication pre-shared-key key ActivePsk1", "ActivePsk1", "admin@PA-3020(active)# set network ike gateway gw1 authentication pre-shared-key key <redacted>")]
	// Built from the grammar: a key with blanks is masked whole, a key that is named like a word of the command is still a key, a mask put there before is captured again.
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key first second", "first second", "set network ike gateway gw1 authentication pre-shared-key key <redacted>")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key key", "key", "set network ike gateway gw1 authentication pre-shared-key key <redacted>")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key authentication pre-shared-key key", "authentication pre-shared-key key", "set network ike gateway gw1 authentication pre-shared-key key <redacted>")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key <redacted>", "<redacted>", "set network ike gateway gw1 authentication pre-shared-key key <redacted>")]
	public void SetFormLine_MasksOnlyTheKey(string line, string secret, string expected)
	{
		// Arrange
		Assert.NotNull(line);
		Assert.NotNull(secret);
		Assert.NotNull(expected);
		RedactionRule rule = Rule();

		// Act
		Match match = rule.Regex.Match(line);
		string redacted = ConfigRedactor.Redact(line);
		string again = ConfigRedactor.Redact(redacted);

		// Assert
		Assert.True(match.Success);
		Assert.Equal(secret, match.Groups["secret"].Value);
		Assert.Equal(expected.IndexOf(ConfigRedactor.MASK, StringComparison.Ordinal), match.Groups["secret"].Index);
		Assert.Contains(rule.Gates, gate => line.Contains(gate, StringComparison.OrdinalIgnoreCase));
		Assert.Equal(expected, redacted);
		Assert.Equal(redacted, again);
	}

	/// <summary>
	/// Verifies, for the spacing and the case the devices and the transports can produce, that the expression of the rule captures the key: leading blanks, a prompt that ends in <c>&gt;</c>, tabs and runs of blanks between
	/// the words, upper case and mixed case words, trailing blanks and a carriage return after the key (not part of it), and a value that is a hexadecimal string.
	/// </summary>
	/// <param name="line">The line with the pre-shared key.</param>
	/// <param name="secret">The text that must be captured.</param>
	[Theory]
	[InlineData("  set network ike gateway gw1 authentication pre-shared-key key LeadBlank1", "LeadBlank1")]
	[InlineData("\tset\tnetwork\tike\tgateway\tgw1\tauthentication\tpre-shared-key\tkey\tTabPsk1", "TabPsk1")]
	[InlineData("set  network ike gateway site-d authentication  pre-shared-key  key   Value1\r", "Value1")]
	[InlineData("set network ike gateway site-d authentication pre-shared-key key Value1   ", "Value1")]
	[InlineData("set network ike gateway site-d authentication pre-shared-key key Value1 \t \r", "Value1")]
	[InlineData("SET NETWORK IKE GATEWAY GW1 AUTHENTICATION PRE-SHARED-KEY KEY UpperPsk1", "UpperPsk1")]
	[InlineData("Set Network Ike Gateway Gw1 Authentication Pre-Shared-Key Key MixedCasePsk1", "MixedCasePsk1")]
	[InlineData("admin@PA-3020> set network ike gateway gw1 authentication pre-shared-key key GtPrompt1", "GtPrompt1")]
	[InlineData("#set network ike gateway gw1 authentication pre-shared-key key NoBlankPrompt1", "NoBlankPrompt1")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key 1234ABCD", "1234ABCD")]
	public void SetFormLine_WithOtherSpacingAndCase_CapturesTheKey(string line, string secret)
	{
		// Arrange
		Assert.NotNull(line);
		Assert.NotNull(secret);
		Regex regex = Rule().Regex;

		// Act
		Match match = regex.Match(line);

		// Assert
		Assert.True(match.Success);
		Assert.Equal(secret, match.Groups["secret"].Value);
	}

	/// <summary>
	/// Verifies the edges of the value: a value with several blanks inside runs to the last non-blank character, a quoted value loses its quotes only when the closing quote is the last thing on the line (blanks and a carriage
	/// return after it do not count), and any other value that holds a quote is masked whole, quotes included (the safe side).
	/// </summary>
	/// <param name="line">The line with the pre-shared key.</param>
	/// <param name="secret">The text that must be captured.</param>
	[Theory]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key first  second   third  ", "first  second   third")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key \"correct horse battery\"  \r", "correct horse battery")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key \"x\"", "x")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key \"unterminated psk", "\"unterminated psk")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key \"two\" \"quoted\"", "\"two\" \"quoted\"")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key \"two\" tail", "\"two\" tail")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key ab\"cd", "ab\"cd")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key ab\"cd\"", "ab\"cd\"")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key \"\"", "\"\"")]
	public void SetFormLine_WithEdgeValues_CapturesTheWholeValue(string line, string secret)
	{
		// Arrange
		Assert.NotNull(line);
		Assert.NotNull(secret);
		Regex regex = Rule().Regex;

		// Act
		Match match = regex.Match(line);

		// Assert
		Assert.True(match.Success);
		Assert.Equal(secret, match.Groups["secret"].Value);
	}

	/// <summary>
	/// Verifies that the expression of the rule finds the key on its own line of a text of several lines (line feed and carriage return plus line feed), takes nothing from the neighbouring lines, and does not read the
	/// next line as the value of a key without one.
	/// </summary>
	/// <param name="text">The text of several lines.</param>
	/// <param name="secret">The text that must be captured.</param>
	[Theory]
	[InlineData("first\nset network ike gateway gw1 authentication pre-shared-key key MultiLine1\nlast", "MultiLine1")]
	[InlineData("first\r\nset network ike gateway gw1 authentication pre-shared-key key CrLf1\r\nlast", "CrLf1")]
	[InlineData("first\r\nset network ike gateway gw1 authentication pre-shared-key key \"Quoted1\"\r\nlast", "Quoted1")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key\nset network ike gateway gw2 authentication pre-shared-key key SecondGw1", "SecondGw1")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key   \r\nset network ike gateway gw2 authentication pre-shared-key key SecondGw2\r\n[edit]", "SecondGw2")]
	public void MultiLineText_FindsTheKeyOnItsOwnLine(string text, string secret)
	{
		// Arrange
		Assert.NotNull(text);
		Assert.NotNull(secret);
		Regex regex = Rule().Regex;

		// Act
		MatchCollection matches = regex.Matches(text);

		// Assert
		Match match = Assert.Single(matches);
		Assert.Equal(secret, match.Groups["secret"].Value);
	}

	#endregion

	#region Look-alike lines

	/// <summary>
	/// Verifies that the expression of the rule does not match a line that is not the flat <c>set</c> form of the key: the keyword alone, a block opener, a word that is merely a keyword, the Cisco keyring and IKEv2
	/// profile lines, the negated and the commented forms, the ASA forms (another rule handles them), a line that has the keyword but does not start with the command word, and the XML tags.
	/// </summary>
	/// <param name="line">The line this rule must leave alone.</param>
	[Theory]
	// The lines of the existing behaviour that stay as they are: bare keywords, block openers and words that are merely keywords.
	[InlineData("pre-shared-key")]
	[InlineData("pre-shared-key   ")]
	[InlineData("pre-shared-key local")]
	[InlineData("pre-shared-key remote")]
	[InlineData("pre-shared-key key")]
	[InlineData("pre-shared-key {")]
	[InlineData("          pre-shared-key {")]
	[InlineData("authentication local pre-share")]
	[InlineData("authentication remote pre-share")]
	[InlineData("authentication pre-share")]
	[InlineData("authentication local pre-share key")]
	[InlineData("authentication local pre-share key   ")]
	[InlineData(" authentication local pre-share")]
	[InlineData("no pre-shared-key local")]
	[InlineData("! pre-shared-key rotated 2025-01-01")]
	[InlineData("IKEv2 local-authentication pre-shared-key *****")]
	[InlineData("keyring key_mgmt_P1 peer ACADIA-2 pre-shared-key cisco123")]
	[InlineData("ikev1 pre-shared-key AsaIkeV1Psk")]
	[InlineData("ikev2 remote-authentication pre-shared-key AsaIkeV2Remote")]
	[InlineData("pre-shared-key hostname vpn.example.com")]
	[InlineData("authentication local pre-share foo bar")]
	[InlineData("<pre-shared-key>")]
	[InlineData("</pre-shared-key>")]
	// Cisco keyring and profile lines with a value: the key of those is for another rule.
	[InlineData("  pre-shared-key local KeyringLocal1")]
	[InlineData("  pre-shared-key remote KeyringRemote1")]
	[InlineData("  pre-shared-key remote 6 !KeyringRemoteHash6==")]
	[InlineData("  pre-shared-key local 0 first second")]
	[InlineData("  pre-shared-key remote hex 1234ABCD")]
	[InlineData("  pre-shared-key 0 ClearPsk1")]
	[InlineData("pre-shared-key address 10.1.0.1 key test123")]
	[InlineData("pre-shared-key address 10.1.0.1 key 6 hashvalue")]
	[InlineData("pre-shared-key local <redacted>")]
	[InlineData(" authentication local pre-share key ProfileLocal1")]
	[InlineData(" authentication remote pre-share key 6 !ProfileHash6==")]
	[InlineData(" authentication remote pre-share key 0 ProfileClear1")]
	// Neighbouring PAN-OS lines of the same gateway and other commands that carry no key.
	[InlineData("admin@PA-3020# set network ike gateway gcp-ike protocol ikev2 ike-crypto-profile default")]
	[InlineData("admin@PA-3020# set network ike gateway gcp-ike local-id id 203.0.113.10")]
	[InlineData("set network ike gateway site-b protocol ikev2 dpd enable yes")]
	[InlineData("set network ike gateway site-a local-id id 0a1b2c3d4e5f")]
	[InlineData("set network ike gateway site-a authentication certificate certificate-profile corp-ca-profile")]
	[InlineData("set network ike gateway pre-shared-key peer-address ip 192.0.2.10")]
	[InlineData("admin@PA-3020# set network tunnel ipsec to-gcp auto-key ike-gateway gcp-ike")]
	[InlineData("show vpn gateway")]
	[InlineData("[edit]")]
	[InlineData("<response status=\"success\" code=\"19\">")]
	// Not the word set, or not at the start of the line: the rule is for the line that is the command.
	[InlineData("authentication pre-shared-key key NoSetPsk1")]
	[InlineData("asset network ike gateway gw1 authentication pre-shared-key key NotSetWord1")]
	[InlineData("description set network ike gateway gw1 authentication pre-shared-key key InText1")]
	[InlineData("! set network ike gateway gw1 authentication pre-shared-key key Comment1")]
	[InlineData("set network ike gateway gw1 xauthentication pre-shared-key key PartOfWord1")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key-extra key PartOfWord2")]
	public void LookAlikeLine_IsNotMatchedByTheRule(string line)
	{
		// Arrange
		Assert.NotNull(line);
		Regex regex = Rule().Regex;

		// Act
		bool matched = regex.IsMatch(line);

		// Assert
		Assert.False(matched);
	}

	/// <summary>
	/// Verifies that the expression of the rule does not match the other forms of the same key, which other rules handle: the curly-brace form of the default output (the key line, the opener lines, the compressed
	/// single line) and the XML form (one line, key line only, entities, attributes, empty elements and tags).
	/// </summary>
	/// <param name="line">The line this rule must leave alone.</param>
	[Theory]
	[InlineData("authentication {")]
	[InlineData("      pre-shared-key {")]
	[InlineData("        key -AQ==0YqslrkFtLPIOYkbepHJQUFJUUw=kvL7m4bbTOvtUbnT5xXZKg==;")]
	[InlineData("        key -AQ==c3ludGgr/ZGVtbytrZXk=U3ludGhldGljL1BsdXMr/w==;")]
	[InlineData("        key \"a;b} c{d\";")]
	[InlineData("        key ;")]
	[InlineData("  key abc123;")]
	[InlineData("authentication { pre-shared-key { key -AQ==c3ludGhldGljZGVtb2tleTE=U3ludGhldGljQmxvYk9ubHk=; } }")]
	[InlineData("<authentication><pre-shared-key><key>-AQ==c3ludGhldGljZGVtb2tleTE=U3ludGhldGljQmxvYk9ubHk=</key></pre-shared-key></authentication>")]
	[InlineData("        <key>-AQ==c3ludGhldGljZGVtb2tleTE=U3ludGhldGljQmxvYk9ubHk=</key>")]
	[InlineData("<key>pa&amp;ss&lt;1</key>")]
	[InlineData("<key admin=\"admin\" dirtyId=\"3\" time=\"2024/01/01 00:00:00\">Winter-Demo-77</key>")]
	[InlineData("<pre-shared-key/>")]
	[InlineData("<key/>")]
	[InlineData("<key></key>")]
	[InlineData("<authentication>")]
	[InlineData("</key>")]
	public void OtherFormOfTheKey_IsNotMatchedByTheRule(string line)
	{
		// Arrange
		Assert.NotNull(line);
		Regex regex = Rule().Regex;

		// Act
		bool matched = regex.IsMatch(line);

		// Assert
		Assert.False(matched);
	}

	/// <summary>
	/// Verifies that a line that stops at <c>pre-shared-key</c>, or at <c>key</c> with only blanks, a carriage return or a line end after it, has no value to mask: nothing is matched, and the next line of a text is
	/// never read as the value.
	/// </summary>
	/// <param name="line">The line this rule must leave alone.</param>
	[Theory]
	[InlineData("set network ike gateway site-a authentication pre-shared-key")]
	[InlineData("set network ike gateway site-a authentication pre-shared-key ")]
	[InlineData("set network ike gateway IKE-GW-2 authentication pre-shared-key key ")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key   ")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key\t")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key\r")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key  \r")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key\nnext line")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key  \nnext line")]
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key\r\nnext line")]
	[InlineData("set network ike gateway key authentication pre-shared-key")]
	[InlineData("admin@PA-3020# set network ike gateway gcp-ike authentication pre-shared-key key")]
	public void LineWithoutAValue_IsNotMatchedByTheRule(string line)
	{
		// Arrange
		Assert.NotNull(line);
		Regex regex = Rule().Regex;

		// Act
		bool matched = regex.IsMatch(line);

		// Assert
		Assert.False(matched);
	}

	#endregion

	#region Rule shape

	/// <summary>
	/// Verifies that the rule is listed once, with the gate word <c>pre-shared-key</c>, so the redactor runs it on the lines that carry the word, with a coverage text that is one plain line of at most 200
	/// characters and names the PAN-OS documentation, with a group named <c>secret</c>, and with a case-insensitive expression.
	/// </summary>
	[Fact]
	public void Rule_HasTheGateWordAndACoverageText()
	{
		// Arrange
		RedactionRule[] rules = [.. BuiltInRedactionRules.All.Where(static rule => rule.Id == RULE_ID)];

		// Act
		RedactionRule rule = Assert.Single(rules);
		bool gated = rule.Gates.Any(static gate => string.Equals(gate, "pre-shared-key", StringComparison.OrdinalIgnoreCase));

		// Assert
		Assert.True(gated);
		Assert.False(string.IsNullOrWhiteSpace(rule.Coverage));
		Assert.True(rule.Coverage.Length <= 200);
		Assert.DoesNotContain("\n", rule.Coverage, StringComparison.Ordinal);
		Assert.DoesNotContain("\r", rule.Coverage, StringComparison.Ordinal);
		Assert.Contains("PAN-OS", rule.Coverage, StringComparison.Ordinal);
		Assert.True(rule.Regex.GroupNumberFromName("secret") >= 0);
		Assert.True(rule.Regex.Options.HasFlag(RegexOptions.IgnoreCase));
	}

	/// <summary>
	/// Verifies that very long lines (runs of blanks with and without a key behind them, many words in front of the tail, a long value, many repeats of the tail without its last word, a long run of prompt
	/// characters) are handled within the time limit of the expression: no exception from the time limit and the same result as for a short line.
	/// </summary>
	[Fact]
	public void HostileLines_AreHandledWithinTheTimeLimit()
	{
		// Arrange
		Regex regex = Rule().Regex;
		const string HEAD = "set network ike gateway gw1 authentication pre-shared-key key";
		string blanks = new(' ', 200_000);
		string words = string.Concat(Enumerable.Repeat("x ", 100_000));
		string repeats = string.Concat(Enumerable.Repeat("authentication pre-shared-key ", 20_000));
		string longValue = new('v', 200_000);

		// Act
		Match noValue = regex.Match(HEAD + blanks);
		Match afterBlanks = regex.Match(HEAD + blanks + "Psk1");
		Match leading = regex.Match(blanks + HEAD + " Psk1");
		Match manyWords = regex.Match("set " + words);
		Match manyWordsThenTail = regex.Match("set " + words + "authentication pre-shared-key key Psk2");
		Match manyRepeats = regex.Match("set " + repeats);
		Match manyRepeatsThenKey = regex.Match("set " + repeats + "authentication pre-shared-key key Psk3");
		Match longKey = regex.Match(HEAD + " " + longValue + blanks);
		Match manyPromptChars = regex.Match(new string('#', 100_000) + "x");
		Match manyWordsOfBlanks = regex.Match("set" + blanks + "x");

		// Assert
		Assert.False(noValue.Success);
		Assert.Equal("Psk1", afterBlanks.Groups["secret"].Value);
		Assert.Equal("Psk1", leading.Groups["secret"].Value);
		Assert.False(manyWords.Success);
		Assert.Equal("Psk2", manyWordsThenTail.Groups["secret"].Value);
		Assert.False(manyRepeats.Success);
		Assert.Equal("Psk3", manyRepeatsThenKey.Groups["secret"].Value);
		Assert.Equal(longValue, longKey.Groups["secret"].Value);
		Assert.False(manyPromptChars.Success);
		Assert.False(manyWordsOfBlanks.Success);
	}

	#endregion
}
