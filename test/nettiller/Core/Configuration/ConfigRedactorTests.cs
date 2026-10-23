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
public sealed class ConfigRedactorTests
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
		RedactionRule[] rules = [.. BuiltInRedactionRules.All, BuiltInRedactionRules.FortiOsSnmpCommunityName, BuiltInRedactionRules.IndentedKey, BuiltInRedactionRules.VyosTrapTargetCommunity];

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
		RedactionRule[] rules = [.. BuiltInRedactionRules.All, BuiltInRedactionRules.FortiOsSnmpCommunityName, BuiltInRedactionRules.IndentedKey, BuiltInRedactionRules.VyosTrapTargetCommunity];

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
		RedactionRule[] rules = [.. BuiltInRedactionRules.All, BuiltInRedactionRules.FortiOsSnmpCommunityName, BuiltInRedactionRules.IndentedKey, BuiltInRedactionRules.VyosTrapTargetCommunity];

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

	#region VyOS brace format

	/// <summary>
	/// Verifies the leak found on a real VyOS 2026.03: in the brace-format <c>show configuration</c> the device masks <c>password</c>, <c>key</c> and <c>encrypted-password</c> itself but prints
	/// the <c>community</c> of a <c>trap-target</c> in clear, on a line with no <c>snmp</c> and no brace, which no rule written for the set format or the block form matched.
	/// </summary>
	[Fact]
	public void Redact_VyosTrapTargetCommunity_IsMaskedWhereTheDevicePrintsItInClear()
	{
		// Arrange
		string text = string.Join('\n', VyosCaptures.ShowConfigurationLines);

		// Act
		string redacted = ConfigRedactor.Redact(text);

		// Assert
		Assert.DoesNotContain("SECRETTRAP", redacted, StringComparison.Ordinal);
		Assert.Contains("        trap-target 192.0.2.5 {\n            community <redacted>\n        }", redacted, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the masks VyOS printed itself (sixteen asterisks) are left exactly as the device printed them: no rule rewrites them to <c>&lt;redacted&gt;</c> or masks them twice.
	/// </summary>
	[Theory]
	[InlineData("            password ****************")]
	[InlineData("                    key ****************")]
	[InlineData("                encrypted-password ****************")]
	[InlineData("            key ****************")]
	public void Redact_ValueAlreadyMaskedByTheDevice_IsLeftAsTheDevicePrintedIt(string line)
	{
		// Act
		string redacted = ConfigRedactor.Redact(line);

		// Assert
		Assert.Same(line, redacted);
	}

	/// <summary>
	/// Verifies the limit of that exemption: only a run of eight or more asterisks is taken for a device mask, so a short password made of asterisks is still masked.
	/// </summary>
	[Theory]
	[InlineData("password ***", "password <redacted>")]
	[InlineData("            key *******", "            key <redacted>")]
	public void Redact_ShortRunOfAsterisks_IsStillMasked(string line, string expected)
	{
		// Act & Assert
		Assert.Equal(expected, ConfigRedactor.Redact(line));
	}

	/// <summary>
	/// Verifies that a bare <c>community</c> line is masked only directly inside a <c>trap-target</c> block (where it is the trap community) and not where it is a BGP community
	/// (<c>set community</c> of a route map), after the block has closed, or in a sibling of the trap target.
	/// </summary>
	[Fact]
	public void Redact_BareCommunityLine_IsMaskedOnlyDirectlyInsideATrapTarget()
	{
		// Arrange
		string[] lines =
		[
			"service {",
			"    snmp {",
			"        trap-target 192.0.2.5 {",
			"            community TrapSecret1",
			"            port 162",
			"        }",
			"        community PublicName {",
			"            authorization ro",
			"        }",
			"        trap-target 192.0.2.6 {",
			"            port 162",
			"        }",
			"        community StrayLeaf",
			"    }",
			"}",
			"policy {",
			"    route-map RM {",
			"        rule 10 {",
			"            set {",
			"                community \"add 65000:100\"",
			"            }",
			"        }",
			"    }",
			"}",
		];

		// Act
		string[] after = ConfigRedactor.Redact(string.Join('\n', lines)).Split('\n');

		// Assert
		Assert.Equal("            community <redacted>", after[3]);
		Assert.Equal("            port 162", after[4]);

		// The block form names the community in its header; that is the secret there (already covered by the Junos block rule).
		Assert.Equal("        community <redacted> {", after[6]);
		Assert.Equal("        community StrayLeaf", after[12]);
		Assert.Equal("                community \"add 65000:100\"", after[19]);
	}

	/// <summary>
	/// Verifies the set-format leak found in <c>show configuration commands</c> of a real VyOS 2026.03, which masks nothing: the REST API key follows <c>keys id &lt;id&gt; key</c>, a bare
	/// <c>key</c> that no keyword rule knew (the brace format masks it). The driver does not retrieve this format.
	/// </summary>
	[Fact]
	public void Redact_VyosSetFormatApiKey_IsMasked()
	{
		// Act & Assert
		Assert.Equal("set service https api keys id admin key <redacted>", ConfigRedactor.Redact("set service https api keys id admin key 'VyosApiKeyValue'"));
	}

	/// <summary>
	/// Verifies that a trap target whose community is quoted (a name with a space) is masked whole, and that tab-indented output is handled like space-indented output.
	/// </summary>
	[Theory]
	[InlineData("trap-target 192.0.2.5 {\n    community \"my secret\"\n}", "trap-target 192.0.2.5 {\n    community <redacted>\n}")]
	[InlineData("trap-target 192.0.2.5 {\n\tcommunity TabSecret\n}", "trap-target 192.0.2.5 {\n\tcommunity <redacted>\n}")]
	public void Redact_TrapTargetCommunityVariants_AreMasked(string text, string expected)
	{
		// Act & Assert
		Assert.Equal(expected, ConfigRedactor.Redact(text));
	}

	#endregion

	#region Non-secret lines

	/// <summary>
	/// Verifies that look-alike lines without a secret pass through unchanged (service password-encryption, key chain, key identifiers, community lists, ...).
	/// </summary>
	[Fact]
	public void Redact_NonSecretLookAlikes_LeavesEveryLineUnchanged()
	{
		// Arrange
		string text = string.Join('\n', ConfigRedactorCorpus.NonSecretLines);

		// Act
		string redacted = ConfigRedactor.Redact(text);

		// Assert
		Assert.Equal(text, redacted);
		Assert.Same(text, redacted);
	}

	/// <summary>
	/// Verifies that lines on which masking one token exposes another (the masked token was the anchor of a second match) are
	/// redacted until stable, so that redacting the result again changes nothing.
	/// </summary>
	[Theory]
	[InlineData("snmp-community-string community auth community aes []")]
	[InlineData("  des56 snmp-community-string community sha community :// authentication-key authentication-key inbound esp")]
	[InlineData("clear aes tacacs-server authentication-key key KEY----- version key priv")]
	[InlineData("snmp-community-string community v0 community v1 community v2")]
	public void Redact_LineWhoseSecondPassFindsMoreSecrets_IsStable(string input)
	{
		// Arrange & Act
		string once = ConfigRedactor.Redact(input);
		string twice = ConfigRedactor.Redact(once);

		// Assert
		Assert.NotEqual(input, once);
		Assert.Equal(once, twice);
	}

	/// <summary>
	/// Verifies that key identifiers inside a key chain are kept but an indented key outside one is masked, even when numeric.
	/// </summary>
	[Fact]
	public void Redact_IndentedKey_IsMaskedOutsideAKeyChainOnly()
	{
		// Arrange
		const string TEXT = "key chain KC1\n key 1\n  key-string 7 108160A000D4\nradius server RS1\n key 12345\ntacacs server T1\n key SecretWord";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Equal("key chain KC1\n key 1\n  key-string 7 <redacted>\nradius server RS1\n key <redacted>\ntacacs server T1\n key <redacted>", redacted);
	}

	/// <summary>
	/// Verifies that the FortiOS SNMP community name is masked only inside <c>config system snmp community</c>.
	/// </summary>
	[Fact]
	public void Redact_FortiOsSnmpCommunityName_IsMaskedOnlyInsideTheCommunityBlock()
	{
		// Arrange
		const string TEXT = "config system snmp community\n    edit 1\n        set name \"comm1\"\n    next\nend\nconfig system interface\n    edit \"port1\"\n        set name \"port1\"\n    next\nend";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Contains("set name <redacted>", redacted, StringComparison.Ordinal);
		Assert.Contains("set name \"port1\"", redacted, StringComparison.Ordinal);
		Assert.DoesNotContain("comm1", redacted, StringComparison.Ordinal);
	}

	#endregion

	#region Output shape

	/// <summary>
	/// Verifies that the command prefix is kept and only the secret is replaced, for the forms named in the requirements.
	/// </summary>
	[Theory]
	[InlineData("enable secret 9 $9$abc$hash", "enable secret 9 <redacted>")]
	[InlineData("enable password 7 0861A0D55422", "enable password 7 <redacted>")]
	[InlineData("username admin privilege 15 secret 5 $1$x$y", "username admin privilege 15 secret 5 <redacted>")]
	[InlineData("username ops password 7 0614F4236050 role x", "username ops password 7 <redacted> role x")]
	[InlineData("username lab password 0 lab pass with spaces", "username lab password 0 <redacted>")]
	[InlineData("snmp-server community public RO", "snmp-server community <redacted> RO")]
	[InlineData("snmp-server host 10.9.9.9 version 2c comm99", "snmp-server host 10.9.9.9 version 2c <redacted>")]
	[InlineData("tacacs-server host 10.5.5.5 key 7 08A1F0D4E402", "tacacs-server host 10.5.5.5 key 7 <redacted>")]
	[InlineData("radius-server key 0 PlainRadiusKey", "radius-server key 0 <redacted>")]
	[InlineData(" neighbor 10.0.0.2 password 7 12401140C0A1", " neighbor 10.0.0.2 password 7 <redacted>")]
	[InlineData("crypto isakmp key MyKey address 10.1.1.2", "crypto isakmp key <redacted> address 10.1.1.2")]
	[InlineData("                encrypted-password \"$1$abcd$hash\"; ## SECRET-DATA", "                encrypted-password <redacted>; ## SECRET-DATA")]
	[InlineData("    community publicJunos {", "    community <redacted> {")]
	[InlineData("        set password ENC AAAABBBB==", "        set password ENC <redacted>")]
	[InlineData("        <phash>$1$abc$hash</phash>", "        <phash><redacted></phash>")]
	[InlineData("set service snmp community snmpPublic authorization 'ro'", "set service snmp community <redacted> authorization 'ro'")]
	[InlineData("set interfaces wireguard wg0 private-key 'abc='", "set interfaces wireguard wg0 private-key <redacted>")]
	[InlineData(" local-user ops password cipher %^%#abc%^%#", " local-user ops password cipher <redacted>")]
	[InlineData("# see http://user:UrlPassw0rd@domain.tld/", "# see http://user:<redacted>@domain.tld/")]
	public void Redact_SecretLine_KeepsThePrefixAndMasksTheValue(string input, string expected)
	{
		// Arrange & Act
		string redacted = ConfigRedactor.Redact(input);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies the in-scope forms in which the type token stays and only the key is masked, and that redacting the result again changes nothing.
	/// </summary>
	[Theory]
	// IOS/IOS-XE IKEv2 keyring: pre-shared-key local|remote [type] key.
	[InlineData("  pre-shared-key local KeyringLocal1", "  pre-shared-key local <redacted>")]
	[InlineData("  pre-shared-key remote KeyringRemote1", "  pre-shared-key remote <redacted>")]
	[InlineData("  pre-shared-key remote 6 !KeyringRemoteHash6==", "  pre-shared-key remote 6 <redacted>")]
	[InlineData("  pre-shared-key local 0 first second", "  pre-shared-key local 0 <redacted>")]
	[InlineData("  pre-shared-key remote hex 1234ABCD", "  pre-shared-key remote hex <redacted>")]
	[InlineData("  pre-shared-key 0 ClearPsk1", "  pre-shared-key 0 <redacted>")]
	// IKEv2 profile: authentication local|remote pre-share key [type] key.
	[InlineData(" authentication local pre-share key ProfileLocal1", " authentication local pre-share key <redacted>")]
	[InlineData(" authentication remote pre-share key 6 !ProfileHash6==", " authentication remote pre-share key 6 <redacted>")]
	[InlineData(" authentication remote pre-share key 0 ProfileClear1", " authentication remote pre-share key 0 <redacted>")]
	// PAN-OS set format.
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key SetFormPsk1", "set network ike gateway gw1 authentication pre-shared-key key <redacted>")]
	// NX-OS/IOS snmp-server user: the privacy algorithm is optional.
	[InlineData("snmp-server user u g auth md5 0x1122 priv 0x3344 localizedkey", "snmp-server user u g auth md5 <redacted> priv <redacted> localizedkey")]
	[InlineData("snmp-server user u g v3 auth sha AuthPw1 priv PrivPw1", "snmp-server user u g v3 auth sha <redacted> priv <redacted>")]
	[InlineData("snmp-server user u g v3 auth sha AuthPw1 priv des56 PrivPw1", "snmp-server user u g v3 auth sha <redacted> priv des56 <redacted>")]
	[InlineData("snmp-server user u g v3 auth md5 encrypted AuthHash1 priv aes 128 clear PrivPw1", "snmp-server user u g v3 auth md5 encrypted <redacted> priv aes 128 clear <redacted>")]
	// IOS XR digest keys: the encrypted|clear marker is a type, not the value.
	[InlineData("ntp authentication-key 1 md5 encrypted 11A011D00140", "ntp authentication-key 1 md5 encrypted <redacted>")]
	[InlineData(" authentication-key 2 md5 clear XrNtpKey1", " authentication-key 2 md5 clear <redacted>")]
	[InlineData("  message-digest-key 1 md5 encrypted 11A011D00140", "  message-digest-key 1 md5 encrypted <redacted>")]
	[InlineData("  message-digest-key 1 md5 clear OspfKey1", "  message-digest-key 1 md5 clear <redacted>")]
	[InlineData("ntp authentication-key 1 md5 11A011D00140 7", "ntp authentication-key 1 md5 <redacted> 7")]
	[InlineData("ip ospf message-digest-key 1 md5 7 11A011D00140", "ip ospf message-digest-key 1 md5 7 <redacted>")]
	// IOS XR IS-IS: the authentication type is not the value.
	[InlineData("  hello-password hmac-md5 encrypted 11A011D00140", "  hello-password hmac-md5 encrypted <redacted>")]
	[InlineData(" lsp-password hmac-md5 clear IsisKey1 level 2", " lsp-password hmac-md5 clear <redacted> level 2")]
	[InlineData("  hello-password text encrypted 11A011D00140", "  hello-password text encrypted <redacted>")]
	[InlineData("isis password IsisPw1 level-1", "isis password <redacted> level-1")]
	// DMVPN.
	[InlineData(" ip nhrp authentication NhrpKey1", " ip nhrp authentication <redacted>")]
	[InlineData(" ipv6 nhrp authentication NhrpKey1", " ipv6 nhrp authentication <redacted>")]
	// Manual IPsec keys and OSPFv3 IPsec.
	[InlineData(" set session-key inbound ah 256 3F1A2B3C", " set session-key inbound ah 256 <redacted>")]
	[InlineData(" set session-key outbound esp 257 cipher AAAA1111 authenticator BBBB2222", " set session-key outbound esp 257 cipher <redacted> authenticator <redacted>")]
	[InlineData(" set session-key inbound esp 257 authenticator BBBB2222", " set session-key inbound esp 257 authenticator <redacted>")]
	[InlineData(" ipv6 ospf authentication ipsec spi 500 md5 A1B2C3D4", " ipv6 ospf authentication ipsec spi 500 md5 <redacted>")]
	[InlineData(" ospfv3 authentication ipsec spi 256 sha1 7 053422C1F080", " ospfv3 authentication ipsec spi 256 sha1 7 <redacted>")]
	[InlineData(" ipv6 ospf encryption ipsec spi 501 esp aes-cbc 128 90F8E7D6 sha1 0F1E2D3C", " ipv6 ospf encryption ipsec spi 501 esp aes-cbc 128 <redacted> sha1 <redacted>")]
	[InlineData(" ipv6 ospf encryption ipsec spi 501 esp null md5 0F1E2D3C", " ipv6 ospf encryption ipsec spi 501 esp null md5 <redacted>")]
	// PAN-OS brace format and VyOS SNMPv3.
	[InlineData("          snmp-community-string cliSnmp77;", "          snmp-community-string <redacted>;")]
	[InlineData("set service snmp v3 user u auth plaintext-key 'AuthKey1'", "set service snmp v3 user u auth plaintext-key <redacted>")]
	[InlineData("set service snmp v3 user u privacy encrypted-key 0xDEADBEEF", "set service snmp v3 user u privacy encrypted-key <redacted>")]
	// Junos trap group: its name is the community string of the traps.
	[InlineData("    trap-group trapComm1 {", "    trap-group <redacted> {")]
	[InlineData("    trap-group \"trap comm\" {", "    trap-group <redacted> {")]
	[InlineData("set snmp trap-group trapComm1 targets 10.4.4.4", "set snmp trap-group <redacted> targets 10.4.4.4")]
	[InlineData("    community \"my comm\" {", "    community <redacted> {")]
	public void Redact_InScopeFormThatUsedToLeak_MasksOnlyTheKeyAndIsIdempotent(string input, string expected)
	{
		// Arrange & Act
		string redacted = ConfigRedactor.Redact(input);
		string again = ConfigRedactor.Redact(redacted);

		// Assert
		Assert.Equal(expected, redacted);
		Assert.Equal(redacted, again);
	}

	/// <summary>
	/// Verifies that the close look-alikes of the forms above (the same keywords with no key, or naming a key chain, a key
	/// identifier or an authentication method) are not masked, so the rules do not over-redact.
	/// </summary>
	[Theory]
	[InlineData(" authentication local pre-share")]
	[InlineData(" authentication remote rsa-sig")]
	[InlineData("pre-shared-key")]
	[InlineData("pre-shared-key local")]
	[InlineData("pre-shared-key key")]
	[InlineData("snmp-server user u g v3")]
	[InlineData("snmp-server user u g v3 priv")]
	[InlineData("ntp authentication-key")]
	[InlineData("ntp trusted-key 1")]
	[InlineData("ntp server 10.1.1.1 key 1")]
	[InlineData("message-digest-key 1 md5")]
	[InlineData("ip nhrp authentication")]
	[InlineData("no ip nhrp authentication")]
	[InlineData("ip nhrp network-id 100")]
	[InlineData("ip nhrp holdtime 300")]
	[InlineData("ipv6 ospf authentication null")]
	[InlineData("ipv6 ospf encryption null")]
	[InlineData("crypto map CM1 10 ipsec-manual")]
	[InlineData("set session-key outbound")]
	[InlineData("set snmp trap-group")]
	[InlineData("    trap-group")]
	[InlineData("        targets {")]
	[InlineData("snmp-community-string")]
	[InlineData("tunnel key 1234")]
	[InlineData("isis authentication key-chain KC")]
	[InlineData("  hello-password keychain KC")]
	[InlineData("standby 1 authentication md5 key-chain KC")]
	public void Redact_LookAlikeOfAnInScopeForm_LeavesTheLineUnchanged(string input)
	{
		// Arrange & Act
		string redacted = ConfigRedactor.Redact(input);

		// Assert
		Assert.Same(input, redacted);
	}

	/// <summary>
	/// Verifies argument handling and that unchanged input is returned as the same instance.
	/// </summary>
	[Fact]
	public void Redact_WithNullEmptyOrCleanText_BehavesPredictably()
	{
		// Arrange
		const string CLEAN = "hostname r1\ninterface Gi0/1\n shutdown";

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => ConfigRedactor.Redact(null!));
		Assert.Equal(string.Empty, ConfigRedactor.Redact(string.Empty));
		Assert.Same(CLEAN, ConfigRedactor.Redact(CLEAN));
	}

	#endregion

	#region Private key blocks

	/// <summary>
	/// Verifies that a PEM private key block keeps its BEGIN and END lines and masks every body line with its indentation.
	/// </summary>
	[Fact]
	public void Redact_PrivateKeyBlock_MasksTheBodyAndKeepsTheMarkers()
	{
		// Arrange
		const string TEXT = "before\n-----BEGIN RSA PRIVATE KEY-----\nMIIEowIBAAKCAQEA\n  Second line\n\n-----END RSA PRIVATE KEY-----\nafter";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Equal("before\n-----BEGIN RSA PRIVATE KEY-----\n<redacted>\n  <redacted>\n\n-----END RSA PRIVATE KEY-----\nafter", redacted);
	}

	/// <summary>
	/// Verifies that the other private key label forms (PKCS#8, encrypted, OpenSSH, EC) are recognized.
	/// </summary>
	[Theory]
	[InlineData("PRIVATE KEY")]
	[InlineData("ENCRYPTED PRIVATE KEY")]
	[InlineData("OPENSSH PRIVATE KEY")]
	[InlineData("EC PRIVATE KEY")]
	[InlineData("DSA PRIVATE KEY")]
	public void Redact_PrivateKeyLabel_IsRecognized(string label)
	{
		// Arrange
		string text = $"-----BEGIN {label}-----\nSECRETBODY\n-----END {label}-----";

		// Act
		string redacted = ConfigRedactor.Redact(text);

		// Assert
		Assert.DoesNotContain("SECRETBODY", redacted, StringComparison.Ordinal);
		Assert.StartsWith($"-----BEGIN {label}-----\n<redacted>\n-----END {label}-----", redacted, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a whole block on a single line (inside a quoted value) has its body masked between the markers.
	/// </summary>
	[Fact]
	public void Redact_SingleLinePrivateKey_MasksTheBodyBetweenTheMarkers()
	{
		// Arrange
		const string TEXT = "set private-key \"-----BEGIN RSA PRIVATE KEY-----MIIEBODY-----END RSA PRIVATE KEY-----\"";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Equal("set private-key \"-----BEGIN RSA PRIVATE KEY-----<redacted>-----END RSA PRIVATE KEY-----\"", redacted);
	}

	/// <summary>
	/// Verifies that key material that follows the BEGIN marker on its own line, or precedes the END marker, is masked.
	/// </summary>
	[Fact]
	public void Redact_KeyMaterialNextToTheMarkers_IsMasked()
	{
		// Arrange
		const string TEXT = "-----BEGIN RSA PRIVATE KEY-----FIRSTPART\nMIDDLE\nLASTPART-----END RSA PRIVATE KEY-----";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Equal("-----BEGIN RSA PRIVATE KEY-----<redacted>\n<redacted>\n<redacted>-----END RSA PRIVATE KEY-----", redacted);
	}

	/// <summary>
	/// Verifies that an unterminated private key block fails closed: everything to the end of the text is masked.
	/// </summary>
	[Fact]
	public void Redact_UnterminatedPrivateKeyBlock_MasksToTheEndOfTheText()
	{
		// Arrange
		const string TEXT = "-----BEGIN RSA PRIVATE KEY-----\nLINE1\nhostname r1\nLINE3";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Equal("-----BEGIN RSA PRIVATE KEY-----\n<redacted>\n<redacted>\n<redacted>", redacted);
	}

	/// <summary>
	/// Verifies that public certificates are not treated as secrets.
	/// </summary>
	[Fact]
	public void Redact_CertificateBlock_IsLeftAlone()
	{
		// Arrange
		const string TEXT = "-----BEGIN CERTIFICATE-----\nMIIDdzCCAl+gAwIBAgIEAgAAuTANBgkqhkiG9w0BAQUFADBaMQswCQYDVQQGEwJJ\n-----END CERTIFICATE-----";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Same(TEXT, redacted);
	}

	#endregion

	#region Extra patterns

	/// <summary>
	/// Verifies that an extra pattern without a <c>secret</c> group masks the whole line and keeps its indentation.
	/// </summary>
	[Fact]
	public void Redact_WithExtraPatternWithoutGroup_MasksTheWholeLine()
	{
		// Arrange
		NetTillerOptions options = new();
		options.SecretLinePatterns.Add(@"^\s*monitoring-token\b");
		const string TEXT = "hostname r1\n  monitoring-token abc123 extra\nend";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT, options.SecretLinePatterns);

		// Assert
		Assert.Equal("hostname r1\n  <redacted>\nend", redacted);
	}

	/// <summary>
	/// Verifies that an extra pattern with a <c>secret</c> group masks only that group.
	/// </summary>
	[Fact]
	public void Redact_WithExtraPatternWithSecretGroup_MasksOnlyTheGroup()
	{
		// Arrange
		string[] patterns = [@"^vendor-license\s+(?<secret>\S+)"];

		// Act
		string redacted = ConfigRedactor.Redact("vendor-license ABCD-1234 expires never", patterns);

		// Assert
		Assert.Equal("vendor-license <redacted> expires never", redacted);
	}

	/// <summary>
	/// Verifies that extra patterns are idempotent and that blank entries are ignored.
	/// </summary>
	[Fact]
	public void Redact_WithExtraPatterns_IsIdempotentAndIgnoresBlankEntries()
	{
		// Arrange
		string[] patterns = ["  ", string.Empty, @"^internal-"];
		const string TEXT = "internal-note secret stuff\nhostname r1";

		// Act
		string once = ConfigRedactor.Redact(TEXT, patterns);
		string twice = ConfigRedactor.Redact(once, patterns);

		// Assert
		Assert.Equal("<redacted>\nhostname r1", once);
		Assert.Equal(once, twice);
	}

	/// <summary>
	/// Verifies that an invalid extra pattern throws instead of being skipped (skipping would silently leak what it should hide).
	/// </summary>
	[Fact]
	public void Redact_WithInvalidExtraPattern_Throws()
	{
		// Arrange
		string[] patterns = ["(unclosed"];

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ConfigRedactor.Redact("hostname r1", patterns));

		// Assert
		Assert.NotNull(exception.InnerException);
	}

	/// <summary>
	/// Verifies that a line the rules keep changing (an extra pattern whose replacement matches again) is masked whole after a
	/// bounded number of passes instead of being returned half masked, and that the result is stable.
	/// </summary>
	[Fact]
	public void Redact_WithExtraPatternThatNeverSettles_MasksTheLineWhole()
	{
		// Arrange
		string[] patterns = [@"^(?<secret>[^\r\n]{1,3})"];
		const string TEXT = "hostname r1\n  ip route 0.0.0.0 0.0.0.0 10.0.0.1";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT, patterns);
		string again = ConfigRedactor.Redact(redacted, patterns);

		// Assert
		Assert.Equal("<redacted>\n  <redacted>", redacted);
		Assert.Equal(redacted, again);
	}

	/// <summary>
	/// Verifies that a line on which an extra pattern exceeds its match timeout is masked whole (fail closed) while other lines are untouched.
	/// </summary>
	[Fact]
	public void Redact_WithCatastrophicExtraPattern_MasksTheStuckLineAndKeepsTheRest()
	{
		// Arrange
		string[] patterns = ["^(a+)+$"];
		string hostile = new string('a', 60) + "!";
		string text = $"hostname r1\n{hostile}\nend";

		// Act
		string redacted = ConfigRedactor.Redact(text, patterns);

		// Assert
		Assert.Equal("hostname r1\n<redacted>\nend", redacted);
	}

	#endregion

	#region Hostile input

	/// <summary>
	/// Verifies that a very long line that mentions a secret word is masked whole, and one that does not is left alone (bounded work per line).
	/// </summary>
	[Fact]
	public void Redact_WithOverlongLines_MasksThoseThatMentionASecretWord()
	{
		// Arrange
		string withSecret = "  " + new string('x', 5000) + " password hunter2";
		string clean = new string('y', 5000);

		// Act
		string redacted = ConfigRedactor.Redact($"{withSecret}\n{clean}");

		// Assert
		Assert.Equal($"  <redacted>\n{clean}", redacted);
	}

	/// <summary>
	/// Verifies that redaction stays idempotent for a line that the mask makes longer than the scan limit (the mask is longer than a short secret): a line of
	/// about 2400 characters whose 600 secrets each grow from one character to the mask is far over 4096 characters afterwards, and it mentions a secret-like
	/// word, so the first redaction masks it whole, as a second one would. Before, the first redaction returned the line with each value masked, and the second
	/// masked it whole, so redacted text changed when it was redacted again.
	/// </summary>
	[Fact]
	public void Redact_WhenMaskingGrowsALineBeyondTheScanLimit_MasksItWholeAndIsIdempotent()
	{
		// Arrange
		string[] patterns = [@"k=(?<secret>\d)"];
		string line = "credential " + string.Concat(Enumerable.Repeat("k=1;", 600));
		Assert.True(line.Length < 4096);

		// Act
		string once = ConfigRedactor.Redact(line, patterns);
		string twice = ConfigRedactor.Redact(once, patterns);

		// Assert
		Assert.Equal(ConfigRedactor.MASK, once);
		Assert.Equal(once, twice);
	}

	/// <summary>
	/// Verifies the other side: a line that grows past the scan limit but mentions no secret-like word keeps its individually masked values (a second
	/// redaction leaves an over-long line without such a word alone), and is idempotent as well.
	/// </summary>
	[Fact]
	public void Redact_WhenMaskingGrowsALineWithoutASecretWordBeyondTheScanLimit_KeepsTheMaskedValuesAndIsIdempotent()
	{
		// Arrange
		string[] patterns = [@"n=(?<secret>\d)"];
		string line = string.Concat(Enumerable.Repeat("n=1;", 600));

		// Act
		string once = ConfigRedactor.Redact(line, patterns);
		string twice = ConfigRedactor.Redact(once, patterns);

		// Assert
		Assert.Equal(string.Concat(Enumerable.Repeat("n=<redacted>;", 600)), once);
		Assert.True(once.Length > 4096);
		Assert.Equal(once, twice);
	}

	/// <summary>
	/// Verifies that adversarial single lines (long token runs, repeated keywords, quotes, semicolons, dollar signs) are processed without catastrophic backtracking: all of them finish within the time limit of the test.
	/// </summary>
	[Fact(Timeout = 180_000)]
	[Trait("Category", "Slow")]
	public async Task Redact_WithAdversarialLines_FinishesQuickly()
	{
		// Arrange
		string[] hostile =
		[
			new string('a', 200_000),
			string.Concat(Enumerable.Repeat("password ", 30_000)),
			"snmp " + string.Concat(Enumerable.Repeat("community ", 400)),
			"snmp-server host 1.2.3.4 " + string.Concat(Enumerable.Repeat("traps ", 600)) + "x",
			new string('a', 4000) + "://",
			"key " + new string('k', 4000),
			string.Concat(Enumerable.Repeat("$1$", 1300)),
			"username " + string.Concat(Enumerable.Repeat("x ", 1900)) + "password",
			"password " + new string('"', 4000),
			"password " + new string(';', 4000),
			"tacacs " + string.Concat(Enumerable.Repeat(" key", 1000)),
			"pre-shared-key address " + string.Concat(Enumerable.Repeat("x ", 1900)),
			"standby " + string.Concat(Enumerable.Repeat(" authentication", 250)),
			"set " + string.Concat(Enumerable.Repeat("a-", 1900)) + "key ",
			"<" + string.Concat(Enumerable.Repeat("password", 500)),
			"pre-shared-key " + string.Concat(Enumerable.Repeat("local ", 600)),
			"authentication " + string.Concat(Enumerable.Repeat("local ", 600)) + "pre-share key",
			"snmp-server user u g " + string.Concat(Enumerable.Repeat("priv ", 700)),
			"snmp-server user u g " + string.Concat(Enumerable.Repeat("auth md5 x priv ", 250)),
			"ntp authentication-key 1 md5 " + string.Concat(Enumerable.Repeat("encrypted ", 350)),
			"message-digest-key 1 md5 " + string.Concat(Enumerable.Repeat("clear ", 600)),
			"ip nhrp authentication " + new string('x', 4000),
			"ip nhrp " + string.Concat(Enumerable.Repeat("authentication ", 250)),
			"hello-password " + string.Concat(Enumerable.Repeat("hmac-md5 text ", 250)),
			"set session-key inbound esp " + string.Concat(Enumerable.Repeat("1 cipher ", 400)),
			"ipv6 ospf encryption ipsec spi " + string.Concat(Enumerable.Repeat("1 esp aes-cbc 128 ", 200)),
			"    trap-group " + new string('a', 3000),
			"set snmp trap-group " + string.Concat(Enumerable.Repeat("\"", 1500)),
		];

		// Act and Assert: a line that backtracks catastrophically runs into the time limit of the test.
		await Task.Run(
			() =>
			{
				foreach (string line in hostile)
				{
					_ = ConfigRedactor.Redact(line);
				}
			},
			TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// Verifies that a large configuration is redacted in linear time.
	/// </summary>
	[Fact(Timeout = 180_000)]
	[Trait("Category", "Slow")]
	public async Task Redact_WithLargeConfiguration_FinishesQuicklyAndMasksEverySecret()
	{
		// Arrange
		string block = "interface Gi0/1\n description uplink to core\n ip address 10.0.0.1 255.255.255.0\n snmp-server community LeakMe RO\n";
		string text = string.Concat(Enumerable.Repeat(block, 20_000));

		// Act
		string redacted = await Task.Run(() => ConfigRedactor.Redact(text), TestContext.Current.CancellationToken);

		// Assert
		Assert.DoesNotContain("LeakMe", redacted, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, over seeded random lines built from keywords, values, and punctuation, that redaction never changes the line
	/// count and is always idempotent.
	/// </summary>
	[Fact]
	public void Redact_WithRandomLines_KeepsLineCountAndIsIdempotent()
	{
		// Arrange
		const int MAX_RETRIES = 3;
		Random random = new(20260925);
		string[] vocabulary =
		[
			"password", "secret", "key", "community", "snmp-server", "0", "5", "7", "9", "$9$abc$def", "cipher", "%^%#x%^%#", "ENC", "set", "enable", "username",
			"privilege", "15", "public", "value123", "\"quoted value\"", "'single'", "tacacs-server", "radius", "host", "10.0.0.1", "version", "2c", "md5", "sha",
			"auth", "priv", "aes", "128", "key-string", "authentication-key", "pre-shared-key", "psk", "<phash>", "</phash>", ";", "##", "SECRET-DATA", "{", "}", "[", "]",
			"://", "user:pass@host", "level", "encryption", "radius-server", "standby", "1", "authentication", "text", "0x1122", "-----BEGIN", "PRIVATE", "KEY-----",
			"local", "remote", "pre-share", "nhrp", "ip", "ipv6", "encrypted", "clear", "hmac-md5", "hello-password", "trap-group", "session-key", "inbound", "esp", "spi", "ipsec",
			"plaintext-key", "snmp-community-string", "authenticator", "message-digest-key", "authentication-key", "ospf", "priv", "localizedkey",
		];

		for (int iteration = 0; iteration < 5000; iteration++)
		{
			string[] lines = [.. Enumerable.Range(0, random.Next(1, 8)).Select(_ =>
				new string(' ', random.Next(0, 3)) + string.Join(' ', Enumerable.Range(0, random.Next(1, 10)).Select(_ => vocabulary[random.Next(vocabulary.Length)])))];
			string text = string.Join('\n', lines);

			// Act
			string once = ConfigRedactor.Redact(text);
			string twice = ConfigRedactor.Redact(once);

			// Every rule has a wall-clock match timeout and a line that hits it is masked whole, so on a busy machine one of the two passes can differ from the other once.
			// A real defect repeats on the seeded input: both passes are computed again from the input, and only a difference that stays fails.
			for (int retry = 0; retry < MAX_RETRIES && once != twice; retry++)
			{
				once = ConfigRedactor.Redact(text);
				twice = ConfigRedactor.Redact(once);
			}

			// Assert
			Assert.Equal(lines.Length, Lines(once).Length);
			Assert.Equal(once, twice);
		}
	}

	#endregion

	#region Options integration

	/// <summary>
	/// Verifies that the configured <see cref="NetTillerOptions.SecretLinePatterns"/> list can be passed straight through.
	/// </summary>
	[Fact]
	public void Redact_WithNetTillerOptionsPatterns_AppliesThem()
	{
		// Arrange
		NetTillerOptions options = new();
		options.SecretLinePatterns.Add(@"^wpa-passphrase\b");

		// Act
		string redacted = ConfigRedactor.Redact("wpa-passphrase Guest2024!\nhostname ap1", options.SecretLinePatterns);

		// Assert
		Assert.Equal("<redacted>\nhostname ap1", redacted);
	}

	#endregion
}
