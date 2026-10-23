// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the redaction rule <c>crypto.ikev2-psk</c>, which masks the pre-shared key of a Cisco IKEv2 or legacy keyring peer (<c>pre-shared-key</c>) and the inline key of an IKEv2 profile line
/// (<c>authentication local|remote pre-share key</c>) and nothing else on the line.
/// </summary>
/// <remarks>
/// The first lines are the ones of the Cisco command references and configuration guides; the others are built from the documented grammar (the direction, the marker and the legacy peer selector in other
/// combinations). A bare keyword, a block opener or a word that is merely a keyword is never taken as the key, and no line is masked as a whole. Every value is made up.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Ikev2PreSharedKeyRuleTests
{
	private const string RULE_ID = "crypto.ikev2-psk";

	private const string GATE_WORD = "pre-share";

	private const int HOSTILE_LENGTH = 10_000;

	private static RedactionRule Rule() => BuiltInRedactionRules.All.Single(static rule => rule.Id == RULE_ID);

	#region Positive lines

	/// <summary>
	/// Verifies, for each line with a pre-shared key, that the line passes the gate of the rule, that the expression of the rule captures the key in the group named <c>secret</c>, at the place where the mask
	/// goes, and that the redactor returns the line with only that text replaced by the mask. The direction (<c>local</c>, <c>remote</c>), the marker (<c>0</c>, <c>6</c>, <c>7</c>, <c>hex</c>, <c>clear</c>,
	/// <c>password</c>, <c>password6</c>) and the legacy peer selector stay visible; a key with blanks inside is masked up to the end of the line. Redacting the result again changes nothing.
	/// </summary>
	/// <param name="line">The line with the pre-shared key.</param>
	/// <param name="secret">The text that must be masked.</param>
	/// <param name="expected">The line after redaction.</param>
	[Theory]
	// Keyring peer lines with a direction and a marker, a key with blanks inside, a hex key and the plain form.
	[InlineData("  pre-shared-key local KeyringLocal1", "KeyringLocal1", "  pre-shared-key local <redacted>")]
	[InlineData("  pre-shared-key remote KeyringRemote1", "KeyringRemote1", "  pre-shared-key remote <redacted>")]
	[InlineData("  pre-shared-key remote 6 !KeyringRemoteHash6==", "!KeyringRemoteHash6==", "  pre-shared-key remote 6 <redacted>")]
	[InlineData("  pre-shared-key local 0 first second", "first second", "  pre-shared-key local 0 <redacted>")]
	[InlineData("  pre-shared-key remote hex 1234ABCD", "1234ABCD", "  pre-shared-key remote hex <redacted>")]
	[InlineData("  pre-shared-key 0 ClearPsk1", "ClearPsk1", "  pre-shared-key 0 <redacted>")]
	// Legacy keyring lines: the peer selector (address with or without a mask, hostname, ipv6) stays, the key after the word key is masked, a marker before the key stays.
	[InlineData("pre-shared-key address 10.1.0.1 key test123", "test123", "pre-shared-key address 10.1.0.1 key <redacted>")]
	[InlineData("pre-shared-key address 10.1.0.1 key 6 hashvalue", "hashvalue", "pre-shared-key address 10.1.0.1 key 6 <redacted>")]
	[InlineData("pre-shared-key address 10.1.0.1 key 6 RHZE[JACMUI\\bcbTdELISAAB", "RHZE[JACMUI\\bcbTdELISAAB", "pre-shared-key address 10.1.0.1 key 6 <redacted>")]
	[InlineData("pre-shared-key address 192.168.0.0 255.255.255.0 key cisco", "cisco", "pre-shared-key address 192.168.0.0 255.255.255.0 key <redacted>")]
	[InlineData("pre-shared-key address 10.2.3.5 key 6 `WHCJYR_Z]GRPF^RXTQfDcfZ]GPAAB", "`WHCJYR_Z]GRPF^RXTQfDcfZ]GPAAB", "pre-shared-key address 10.2.3.5 key 6 <redacted>")]
	[InlineData("pre-shared-key hostname mydomain.com key cisco", "cisco", "pre-shared-key hostname mydomain.com key <redacted>")]
	[InlineData("pre-shared-key hostname mydomain.com key 6 aE_REHDcOfYCPF^RXTQfDJYVVNSAAB", "aE_REHDcOfYCPF^RXTQfDJYVVNSAAB", "pre-shared-key hostname mydomain.com key 6 <redacted>")]
	[InlineData("pre-shared-key ipv6 2001:db8::1 key Secret123", "Secret123", "pre-shared-key ipv6 2001:db8::1 key <redacted>")]
	// IKEv2 profile lines with an inline key.
	[InlineData(" authentication local pre-share key ProfileLocal1", "ProfileLocal1", " authentication local pre-share key <redacted>")]
	[InlineData(" authentication remote pre-share key 6 !ProfileHash6==", "!ProfileHash6==", " authentication remote pre-share key 6 <redacted>")]
	[InlineData(" authentication remote pre-share key 0 ProfileClear1", "ProfileClear1", " authentication remote pre-share key 0 <redacted>")]
	[InlineData("authentication local pre-share key 0 Sup3rSecret", "Sup3rSecret", "authentication local pre-share key 0 <redacted>")]
	[InlineData("authentication local pre-share key Sup3rSecret", "Sup3rSecret", "authentication local pre-share key <redacted>")]
	// Cisco IOS and IOS XE command references and FlexVPN guides: the keyring peer examples.
	[InlineData("pre-shared-key local key-1", "key-1", "pre-shared-key local <redacted>")]
	[InlineData("pre-shared-key remote key-2", "key-2", "pre-shared-key remote <redacted>")]
	[InlineData("pre-shared-key key-1", "key-1", "pre-shared-key <redacted>")]
	[InlineData("pre-shared-key local Cisco123", "Cisco123", "pre-shared-key local <redacted>")]
	[InlineData("pre-shared-key hex 0x6A6B6C", "0x6A6B6C", "pre-shared-key hex <redacted>")]
	[InlineData("pre-shared-key cisco123", "cisco123", "pre-shared-key <redacted>")]
	// Cisco IOS XR system security guides: the keyring peer with a clear, password or password6 marker, and a key with a punctuation mark inside.
	[InlineData("pre-shared-key password 0822455D0A16", "0822455D0A16", "pre-shared-key password <redacted>")]
	[InlineData("pre-shared-key clear cisco123", "cisco123", "pre-shared-key clear <redacted>")]
	[InlineData("pre-shared-key cisco123!cisco123", "cisco123!cisco123", "pre-shared-key <redacted>")]
	// An already masked value is matched again and stays masked.
	[InlineData("pre-shared-key local <redacted>", "<redacted>", "pre-shared-key local <redacted>")]
	[InlineData("pre-shared-key address 10.1.0.1 key 6 <redacted>", "<redacted>", "pre-shared-key address 10.1.0.1 key 6 <redacted>")]
	[InlineData("authentication local pre-share key 6 <redacted>", "<redacted>", "authentication local pre-share key 6 <redacted>")]
	// Built from the grammar: direction with marker 6 or 0, a key with blanks inside, a marker 7 on a legacy line, a key that is named like a keyword.
	[InlineData("pre-shared-key remote 6 Qm_Zk[Tp^v9AAB", "Qm_Zk[Tp^v9AAB", "pre-shared-key remote 6 <redacted>")]
	[InlineData("  pre-shared-key local 0 Secret123", "Secret123", "  pre-shared-key local 0 <redacted>")]
	[InlineData(" authentication remote pre-share key 6 Qm_Zk[Tp^v9AAB", "Qm_Zk[Tp^v9AAB", " authentication remote pre-share key 6 <redacted>")]
	[InlineData("pre-shared-key local my secret phrase", "my secret phrase", "pre-shared-key local <redacted>")]
	[InlineData("pre-shared-key address 10.1.0.1 key my pass phrase", "my pass phrase", "pre-shared-key address 10.1.0.1 key <redacted>")]
	[InlineData("pre-shared-key address 10.1.0.1 key 7 0A1B2C3D", "0A1B2C3D", "pre-shared-key address 10.1.0.1 key 7 <redacted>")]
	[InlineData("pre-shared-key address 10.1.0.1 key key", "key", "pre-shared-key address 10.1.0.1 key <redacted>")]
	public void KeyLine_MasksOnlyTheKey(string line, string secret, string expected)
	{
		// Arrange
		Assert.NotNull(line);
		Assert.NotNull(secret);
		Assert.NotNull(expected);
		Regex regex = Rule().Regex;

		// Act
		bool gated = line.Contains(GATE_WORD, StringComparison.OrdinalIgnoreCase);
		Match match = regex.Match(line);
		string redacted = ConfigRedactor.Redact(line);
		string again = ConfigRedactor.Redact(redacted);

		// Assert
		Assert.True(gated);
		Assert.True(match.Success);
		Assert.Equal(secret, match.Groups["secret"].Value);
		Assert.Equal(expected.IndexOf(ConfigRedactor.MASK, StringComparison.Ordinal), match.Groups["secret"].Index);
		Assert.Equal(expected, redacted);
		Assert.Equal(redacted, again);
	}

	/// <summary>
	/// Verifies that a keyring key that follows the <c>password6</c> marker is found by the rule, and that the whole redactor leaves no clear key in the line: the rule for values after the
	/// keyword <c>password</c> may also mask the marker word, which over-masks on the safe side, so the exact text of the redacted line is not pinned.
	/// </summary>
	[Fact]
	public void KeyLine_WithThePassword6Marker_IsFoundAndMaskedByTheRedactor()
	{
		// Arrange
		const string KEY = "62415744534e564365625c544e5b68594d4158515d4f6768436845556747414142";
		string line = "pre-shared-key password6 " + KEY;

		// Act
		Match match = Rule().Regex.Match(line);
		string redacted = ConfigRedactor.Redact(line);
		string again = ConfigRedactor.Redact(redacted);

		// Assert
		Assert.True(match.Success);
		Assert.Equal(KEY, match.Groups["secret"].Value);
		Assert.DoesNotContain(KEY, redacted, StringComparison.Ordinal);
		Assert.Contains(ConfigRedactor.MASK, redacted, StringComparison.Ordinal);
		Assert.Equal(redacted, again);
	}

	/// <summary>
	/// Verifies, for the spacing the devices and the transports can produce, that the expression of the rule captures the key: tabs between the tokens, a carriage return or blanks at the end of the line
	/// (not part of the key), upper case keywords, a lone digit that is the key and not a marker, and words that only start like a keyword (<c>local-key-1</c>, <c>keyring1</c>, <c>hexadecimal</c>).
	/// </summary>
	/// <param name="line">The line with the pre-shared key.</param>
	/// <param name="secret">The text that must be captured.</param>
	[Theory]
	[InlineData("\tpre-shared-key\tlocal\t0\tSecret1", "Secret1")]
	[InlineData("authentication\tlocal\tpre-share\tkey\t0\tSecret1", "Secret1")]
	[InlineData("PRE-SHARED-KEY LOCAL Cisco123\r", "Cisco123")]
	[InlineData("pre-shared-key local Secret1   ", "Secret1")]
	[InlineData("pre-shared-key local Secret1\t \r", "Secret1")]
	[InlineData("pre-shared-key local   0    Secret1", "Secret1")]
	[InlineData("PRE-SHARED-KEY ADDRESS 10.1.0.1 KEY 6 AbC", "AbC")]
	[InlineData("AUTHENTICATION REMOTE PRE-SHARE KEY 6 AbC", "AbC")]
	[InlineData("authentication remote pre-share key some phrase here", "some phrase here")]
	[InlineData("pre-shared-key local 6", "6")]
	[InlineData("pre-shared-key local 6   ", "6")]
	[InlineData("pre-shared-key 0", "0")]
	[InlineData("pre-shared-key address 10.1.0.1 key 6", "6")]
	[InlineData("authentication local pre-share key 6", "6")]
	[InlineData("pre-shared-key local 0abc def", "0abc def")]
	[InlineData("pre-shared-key local 6abc", "6abc")]
	[InlineData("pre-shared-key local-key-1", "local-key-1")]
	[InlineData("pre-shared-key keyring1", "keyring1")]
	[InlineData("pre-shared-key key foo", "key foo")]
	[InlineData("pre-shared-key {abc", "{abc")]
	[InlineData("pre-shared-key local hexadecimal 6A6B6C", "hexadecimal 6A6B6C")]
	[InlineData("pre-shared-key local ascii-text Secret123", "ascii-text Secret123")]
	public void KeyLine_WithOtherSpacingAndCase_CapturesTheKey(string line, string secret)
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

	#endregion

	#region Look-alike lines

	/// <summary>
	/// Verifies that the expression of the rule does not match a line that carries no key or no key part: a bare command word, a command word with a direction, a marker or the word <c>key</c> only, a block opener,
	/// a legacy peer selector without the word <c>key</c> and its value, a profile line without an inline key, the negated form, a comment, an XML tag, a line that does not start with the command word (the
	/// ASA forms, the keyring line with a prefix), a profile line with the word <c>pre-shared</c> or <c>pre-share-deprecated</c>, and the neighbouring commands. Other rules may still mask a secret on some of these
	/// lines (the ASA forms); this rule must not, and it never masks a line as a whole.
	/// </summary>
	/// <param name="line">The line this rule must leave alone.</param>
	[Theory]
	// A bare command word, a direction, the word key or a block opener: a keyword is never the key.
	[InlineData("pre-shared-key")]
	[InlineData("pre-shared-key   ")]
	[InlineData("pre-shared-key local")]
	[InlineData("pre-shared-key remote")]
	[InlineData("pre-shared-key key")]
	[InlineData("pre-shared-key {")]
	[InlineData("          pre-shared-key {")]
	[InlineData("pre-shared-key {   ")]
	[InlineData("pre-shared-key local   ")]
	[InlineData("pre-shared-key remote\r")]
	[InlineData("pre-shared-key local key")]
	[InlineData("pre-shared-key local {")]
	[InlineData("pre-shared-key hex")]
	[InlineData("pre-shared-key remote hex")]
	[InlineData("pre-shared-key hex {")]
	[InlineData("pre-shared-key clear")]
	[InlineData("pre-shared-key password")]
	[InlineData("pre-shared-key password6")]
	// A profile line without an inline key.
	[InlineData("authentication local pre-share")]
	[InlineData("authentication remote pre-share")]
	[InlineData("authentication pre-share")]
	[InlineData("authentication local pre-share key")]
	[InlineData("authentication local pre-share key   ")]
	[InlineData("authentication local pre-share key  \r")]
	[InlineData(" authentication local pre-share")]
	[InlineData("authentication local pre-share foo bar")]
	[InlineData("authentication local pre-share key-x foo")]
	[InlineData("authentication local pre-shared")]
	[InlineData("authentication pre-shared")]
	[InlineData("authentication local pre-shared key foo")]
	[InlineData("authentication local pre-share-deprecated")]
	[InlineData("authentication remote anyconnect-eap aggregate")]
	// A legacy peer selector without the word key or without a value after it: not a key line, and no whole-line fallback.
	[InlineData("pre-shared-key hostname vpn.example.com")]
	[InlineData("pre-shared-key address")]
	[InlineData("pre-shared-key address 10.1.0.1")]
	[InlineData("pre-shared-key address 10.1.0.1 key")]
	[InlineData("pre-shared-key address 10.1.0.1 key   ")]
	[InlineData("pre-shared-key address 10.1.0.1 255.255.255.0")]
	[InlineData("pre-shared-key address 10.0.0.1 secret abc")]
	[InlineData("pre-shared-key hostname vpn.example.com key")]
	[InlineData("pre-shared-key ipv6 2001:db8::/32")]
	// The negated form, a comment, an XML tag, a description, a plural.
	[InlineData("no pre-shared-key local")]
	[InlineData("! pre-shared-key rotated 2025-01-01")]
	[InlineData("<pre-shared-key>")]
	[InlineData("</pre-shared-key>")]
	[InlineData("description symmetric pre-shared key for the hub/spoke")]
	[InlineData("pre-shared-keys local foo")]
	// A line that does not start with the command word: the ASA forms (another rule handles them) and the keyring line with a prefix.
	[InlineData("IKEv2 local-authentication pre-shared-key *****")]
	[InlineData("ikev1 pre-shared-key AsaIkeV1Psk")]
	[InlineData("ikev2 remote-authentication pre-shared-key AsaIkeV2Remote")]
	[InlineData("keyring key_mgmt_P1 peer ACADIA-2 pre-shared-key cisco123")]
	// Neighbouring commands without the gate word.
	[InlineData("keyring local KEYRNG")]
	[InlineData("crypto ikev2 keyring KEYRNG")]
	[InlineData("match identity remote key-id *$AnyConnectClient$*")]
	[InlineData("password encryption aes")]
	[InlineData("crypto isakmp key cisco address 172.16.10.2")]
	[InlineData("crypto isakmp key 6 FLgBaJHXdYY_AcHZZMgQ_RhTDJXHUBAAB address 10.1.1.1")]
	[InlineData("ppk manual id peer1 key hex 3a4b5c78")]
	[InlineData("key config-key password-encrypt testkey123")]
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

	#endregion

	#region Rule shape

	/// <summary>
	/// Verifies that the rule is listed with the gate word <c>pre-share</c>, so the redactor runs it on the lines that carry the word, with a coverage text that is one plain sentence of at most 200 characters
	/// (no line break), with the group named <c>secret</c>, and with a time limit on the expression.
	/// </summary>
	[Fact]
	public void Rule_HasTheGateWordAndACoverageText()
	{
		// Arrange
		RedactionRule rule = Rule();

		// Act
		bool gated = rule.Gates.Any(static gate => string.Equals(gate, GATE_WORD, StringComparison.OrdinalIgnoreCase));

		// Assert
		Assert.True(gated);
		Assert.False(string.IsNullOrWhiteSpace(rule.Coverage));
		Assert.True(rule.Coverage.Length <= 200);
		Assert.False(rule.Coverage.Contains('\n', StringComparison.Ordinal));
		Assert.False(rule.Coverage.Contains('\r', StringComparison.Ordinal));
		Assert.True(rule.Regex.GroupNumberFromName("secret") >= 0);
		Assert.NotEqual(Regex.InfiniteMatchTimeout, rule.Regex.MatchTimeout);
	}

	/// <summary>
	/// Verifies that lines of about 10,000 characters (long runs of blanks before, inside and after the key, a very long key, many words, many tokens that almost fit) are handled within the time limit of the
	/// expression: no exception from the time limit, and the same result as for a short line.
	/// </summary>
	[Fact]
	public void HostileLongLines_AreHandledWithinTheTimeLimit()
	{
		// Arrange
		Regex regex = Rule().Regex;
		string blanks = new(' ', HOSTILE_LENGTH);
		string longKey = new('a', HOSTILE_LENGTH);
		string words = string.Concat(Enumerable.Repeat("a ", HOSTILE_LENGTH / 2));

		// Act
		Match blanksAfterCommand = regex.Match("pre-shared-key" + blanks);
		Match blanksBefore = regex.Match(blanks + "pre-shared-key local Secret1");
		Match blanksAfterDirection = regex.Match("pre-shared-key local" + blanks);
		Match blanksThenKey = regex.Match("pre-shared-key local" + blanks + "x");
		Match blanksAfterMarker = regex.Match("pre-shared-key local 6" + blanks);
		Match blanksAfterKey = regex.Match("pre-shared-key local abc" + blanks);
		Match blanksInsideKey = regex.Match("pre-shared-key local a" + blanks + "b" + blanks);
		Match veryLongKey = regex.Match("pre-shared-key local " + longKey);
		Match manyWords = regex.Match("pre-shared-key local " + words);
		Match mixedBlanks = regex.Match("pre-shared-key" + string.Concat(Enumerable.Repeat("\t ", HOSTILE_LENGTH / 2)) + "x");
		Match manyTokensNoKey = regex.Match("pre-shared-key address " + words);
		Match manyKeyWords = regex.Match("pre-shared-key address a b " + string.Concat(Enumerable.Repeat("key ", HOSTILE_LENGTH / 4)));
		Match blanksAfterBrace = regex.Match("pre-shared-key {" + blanks);
		Match blanksAfterKeyword = regex.Match("pre-shared-key key" + blanks);
		Match blanksAfterLegacyKey = regex.Match("pre-shared-key address a key" + blanks);
		Match blanksAfterLegacyMarker = regex.Match("pre-shared-key address a key 6" + blanks);
		Match blanksAfterProfileKey = regex.Match("authentication local pre-share key" + blanks);
		Match blanksAfterProfileMarker = regex.Match("authentication local pre-share key 6" + blanks);
		Match longProfileKey = regex.Match("authentication local pre-share key " + longKey);
		Match blanksAfterAuthentication = regex.Match("authentication" + blanks);

		// Assert
		Assert.False(blanksAfterCommand.Success);
		Assert.Equal("Secret1", blanksBefore.Groups["secret"].Value);
		Assert.False(blanksAfterDirection.Success);
		Assert.Equal("x", blanksThenKey.Groups["secret"].Value);
		Assert.Equal("6", blanksAfterMarker.Groups["secret"].Value);
		Assert.Equal("abc", blanksAfterKey.Groups["secret"].Value);
		Assert.Equal("a" + blanks + "b", blanksInsideKey.Groups["secret"].Value);
		Assert.Equal(longKey, veryLongKey.Groups["secret"].Value);
		Assert.Equal(words.TrimEnd(), manyWords.Groups["secret"].Value);
		Assert.Equal("x", mixedBlanks.Groups["secret"].Value);
		Assert.False(manyTokensNoKey.Success);
		Assert.True(manyKeyWords.Success);
		Assert.False(blanksAfterBrace.Success);
		Assert.False(blanksAfterKeyword.Success);
		Assert.False(blanksAfterLegacyKey.Success);
		Assert.Equal("6", blanksAfterLegacyMarker.Groups["secret"].Value);
		Assert.False(blanksAfterProfileKey.Success);
		Assert.Equal("6", blanksAfterProfileMarker.Groups["secret"].Value);
		Assert.Equal(longKey, longProfileKey.Groups["secret"].Value);
		Assert.False(blanksAfterAuthentication.Success);
	}

	#endregion
}
