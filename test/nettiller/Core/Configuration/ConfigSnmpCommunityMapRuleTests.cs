// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the redaction rule <c>snmp.community-map</c>, which masks the community name of an SNMP MIB community map (<c>snmp mib community-map</c>, <c>snmp-server mib community-map</c> and
/// <c>snmp-server community-map</c> of Cisco IOS, IOS XE, NX-OS and IOS XR) and nothing else on the line.
/// </summary>
/// <remarks>
/// The first lines are the ones of the Cisco command references and configuration guides; the others are built from the documented grammar (the type marker and the option pairs in other orders). Every value is made up.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigSnmpCommunityMapRuleTests
{
	private const string RULE_ID = "snmp.community-map";

	private static RedactionRule Rule() => BuiltInRedactionRules.All.Single(static rule => rule.Id == RULE_ID);

	#region Positive lines

	/// <summary>
	/// Verifies, for each line with a community map, that the expression of the rule captures the community name in the group named <c>secret</c>, at the place where the mask goes, and that the redactor returns the
	/// line with only that token replaced by the mask. The type marker (<c>clear</c>, <c>encrypted</c>, <c>0</c> or <c>7</c>) is kept and the value after it is masked, unless nothing but an option keyword follows it, in
	/// which case the marker word is the name of the community. Redacting the result again changes nothing.
	/// </summary>
	/// <param name="line">The line with the community map.</param>
	/// <param name="secret">The token that must be masked.</param>
	/// <param name="expected">The line after redaction.</param>
	[Theory]
	// Cisco IOS and IOS XE command references and the SNMP support over VPNs guide: snmp mib community-map.
	[InlineData("snmp mib community-map community1 context context1", "community1", "snmp mib community-map <redacted> context context1")]
	[InlineData("snmp mib community-map commA context A target-list commAvpn", "commA", "snmp mib community-map <redacted> context A target-list commAvpn")]
	[InlineData("snmp mib community-map community1 context context1 target-list commAVpn", "community1", "snmp mib community-map <redacted> context context1 target-list commAVpn")]
	[InlineData("snmp mib community-map community1 engineid 876543211234", "community1", "snmp mib community-map <redacted> engineid 876543211234")]
	[InlineData("snmp mib community-map abc context ctx", "abc", "snmp mib community-map <redacted> context ctx")]
	// Cisco NX-OS command references and configuration guides: snmp-server mib community-map.
	[InlineData("snmp-server mib community-map public context public1", "public", "snmp-server mib community-map <redacted> context public1")]
	[InlineData("snmp-server mib community-map my_acl_for_public context public1", "my_acl_for_public", "snmp-server mib community-map <redacted> context public1")]
	[InlineData("snmp-server mib community-map snmpdefault context def", "snmpdefault", "snmp-server mib community-map <redacted> context def")]
	// Cisco IOS XR command reference and general administration guide: snmp-server community-map.
	[InlineData("snmp-server community-map sample2 context sample1", "sample2", "snmp-server community-map <redacted> context sample1")]
	[InlineData("snmp-server community-map V1 context V1_bgp", "V1", "snmp-server community-map <redacted> context V1_bgp")]
	[InlineData("snmp-server community-map public context BGP_Context", "public", "snmp-server community-map <redacted> context BGP_Context")]
	// Built from the grammar: the type marker of IOS XR (clear, encrypted) and of IOS XE (0, 7), then the value.
	[InlineData("snmp-server community-map encrypted 0A1B2C3D4E5F context ctx1", "0A1B2C3D4E5F", "snmp-server community-map encrypted <redacted> context ctx1")]
	[InlineData("snmp-server community-map clear Sup3rS3cret context ctx1", "Sup3rS3cret", "snmp-server community-map clear <redacted> context ctx1")]
	[InlineData("snmp mib community-map 7 0A1B2C3D4E5F context ctx", "0A1B2C3D4E5F", "snmp mib community-map 7 <redacted> context ctx")]
	[InlineData("snmp mib community-map 0 MixedCase_Name context ctx", "MixedCase_Name", "snmp mib community-map 0 <redacted> context ctx")]
	// Built from the grammar: the whole option chain, a community that is named like a marker, mixed case and the option pairs in another order.
	[InlineData("snmp mib community-map Ab-1.x context ctx1 engineid 876543211234 security-name secname1 target-list tl1", "Ab-1.x", "snmp mib community-map <redacted> context ctx1 engineid 876543211234 security-name secname1 target-list tl1")]
	[InlineData("snmp mib community-map 7 context ctx", "7", "snmp mib community-map <redacted> context ctx")]
	[InlineData("snmp-server community-map clear context ctx", "clear", "snmp-server community-map <redacted> context ctx")]
	[InlineData("snmp-server mib community-map PuBlIc_Rw context Ctx1", "PuBlIc_Rw", "snmp-server mib community-map <redacted> context Ctx1")]
	[InlineData("snmp mib community-map c1 target-list tl1 context ctx1", "c1", "snmp mib community-map <redacted> target-list tl1 context ctx1")]
	public void CommunityMapLine_MasksOnlyTheCommunityName(string line, string secret, string expected)
	{
		// Arrange
		Regex regex = Rule().Regex;

		// Act
		Match match = regex.Match(line);
		string redacted = ConfigRedactor.Redact(line);
		string again = ConfigRedactor.Redact(redacted);

		// Assert
		Assert.True(match.Success);
		Assert.Equal(secret, match.Groups["secret"].Value);
		Assert.NotNull(expected);
		Assert.Equal(expected.IndexOf(ConfigRedactor.MASK, StringComparison.Ordinal), match.Groups["secret"].Index);
		Assert.Equal(expected, redacted);
		Assert.Equal(redacted, again);
	}

	/// <summary>
	/// Verifies, for the spacing the devices and the transports can produce, that the expression of the rule captures the community name: leading blanks, tabs between the tokens, a carriage return at the end, upper case
	/// keywords, a line that holds the name only, and a marker word that is alone (a community named like a marker).
	/// </summary>
	/// <param name="line">The line with the community map.</param>
	/// <param name="secret">The token that must be captured.</param>
	[Theory]
	[InlineData("  snmp mib community-map c1 context x", "c1")]
	[InlineData("\tsnmp-server\tmib\tcommunity-map\tc1\tcontext\tx", "c1")]
	[InlineData("snmp mib community-map c1 context x\r", "c1")]
	[InlineData("SNMP-SERVER COMMUNITY-MAP ENCRYPTED AbCdEf CONTEXT X", "AbCdEf")]
	[InlineData("snmp mib community-map c1", "c1")]
	[InlineData("snmp mib community-map 7", "7")]
	[InlineData("snmp-server community-map encrypted", "encrypted")]
	[InlineData("snmp mib community-map 7  context ctx", "7")]
	public void CommunityMapLine_WithOtherSpacingAndCase_CapturesTheCommunityName(string line, string secret)
	{
		// Arrange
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
	/// Verifies that the expression of the rule does not match a neighbouring command (the community definition, the context, the target list, the notification host, the engine identifier), a line that holds the gate
	/// word as the name of another object or as a part of a longer word, or a map line without a community name. Other rules may still mask a secret on some of these lines (the community definition, the
	/// notification host); this rule must not.
	/// </summary>
	/// <param name="line">The line this rule must leave alone.</param>
	[Theory]
	[InlineData("snmp-server community V1 RW")]
	[InlineData("snmp-server context V1_bgp")]
	[InlineData("snmp mib target list commAvpn vrf CustomerA")]
	[InlineData("snmp-server host 198.51.100.1 traps version 2c public")]
	[InlineData("snmp-server engineID local 1234567890abcdef1234567890abcdef")]
	[InlineData("route-map community-map permit 10")]
	[InlineData("community-set community-map")]
	[InlineData(" description uplink to community-map lab")]
	[InlineData("ip community-list standard community-map permit 65000:100")]
	[InlineData("snmp-server location community-mapping-room")]
	[InlineData("snmp mib community-map")]
	[InlineData("snmp-server community-map ")]
	public void LookAlikeLine_IsNotMatchedByTheRule(string line)
	{
		// Arrange
		Regex regex = Rule().Regex;

		// Act
		bool matched = regex.IsMatch(line);

		// Assert
		Assert.False(matched);
	}

	#endregion

	#region Rule shape

	/// <summary>
	/// Verifies that the rule is listed with the gate word <c>community-map</c>, so the redactor runs it on the lines that carry the word, and with a coverage text that names its source.
	/// </summary>
	[Fact]
	public void Rule_HasTheGateWordAndACoverageText()
	{
		// Arrange
		RedactionRule rule = Rule();

		// Act
		bool gated = rule.Gates.Any(static gate => string.Equals(gate, "community-map", StringComparison.OrdinalIgnoreCase));

		// Assert
		Assert.True(gated);
		Assert.False(string.IsNullOrWhiteSpace(rule.Coverage));
		Assert.True(rule.Regex.GroupNumberFromName("secret") >= 0);
	}

	/// <summary>
	/// Verifies that very long runs of blanks, with and without a community name behind them, are handled within the time limit of the expression: no exception from the time limit and the same result as for a short run.
	/// </summary>
	[Fact]
	public void HostileBlankRuns_AreHandledWithinTheTimeLimit()
	{
		// Arrange
		Regex regex = Rule().Regex;
		string blanks = new(' ', 200_000);

		// Act
		Match noName = regex.Match("snmp mib community-map" + blanks);
		Match markerOnly = regex.Match("snmp mib community-map 7" + blanks);
		Match afterMarker = regex.Match("snmp mib community-map 7" + blanks + "Name1");
		Match leading = regex.Match(blanks + "snmp mib community-map c1");

		// Assert
		Assert.False(noName.Success);
		Assert.Equal("7", markerOnly.Groups["secret"].Value);
		Assert.Equal("Name1", afterMarker.Groups["secret"].Value);
		Assert.Equal("c1", leading.Groups["secret"].Value);
	}

	#endregion
}
