// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the built-in redaction rule for the manually configured IPsec session keys of a crypto map entry (the <c>set session-key</c> lines): every key on the line is masked, and the SPI, the keywords, the direction
/// and the white space around them are not.
/// </summary>
/// <remarks>
/// Most of the lines are the examples that the Cisco documentation of the command prints (IOS, IOS XE and IOS XR), with their example keys; the others are constructed from the grammar of the command, and one is a line
/// of the syntax of another Cisco operating system that shares the command name. The rule is run on one line at a time, so a key that a document wraps onto a line of its own is outside what it can see.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRedactorSessionKeyTests
{
	private const string RULE_ID = "crypto.session-key";

	private static RedactionRule SessionKeyRule() => BuiltInRedactionRules.All.Single(static rule => rule.Id == RULE_ID);

	private static string[] Secrets(Match match) => [.. match.Groups["secret"].Captures.Select(static capture => capture.Value)];

	private static string MaskSecrets(Regex regex, string line)
	{
		string masked = line;
		foreach (Capture capture in regex.Match(line).Groups["secret"].Captures.OrderByDescending(static capture => capture.Index))
		{
			masked = string.Concat(masked.AsSpan(0, capture.Index), ConfigRedactor.MASK, masked.AsSpan(capture.Index + capture.Length));
		}

		return masked;
	}

	/// <summary>
	/// Verifies, for each session key line, that the expression of the rule captures every key of the line in the order they appear and nothing else (not the SPI, the direction, the protocol or a keyword), that replacing
	/// the captures leaves the rest of the line byte for byte as it was, including the leading blanks and an SPI that shares its digits with a key, that a second pass over the result changes nothing, and that the redactor
	/// leaves no key in its output.
	/// </summary>
	/// <param name="line">The configuration line.</param>
	/// <param name="expected">The line with each key replaced by the mask.</param>
	/// <param name="firstSecret">The first key of the line.</param>
	/// <param name="secondSecret">The second key of the line, or <see langword="null"/> when the line has one key.</param>
	[Theory]
	[InlineData(" set session-key inbound ah 300 1111111111111111111111111111111111111111", " set session-key inbound ah 300 <redacted>", "1111111111111111111111111111111111111111", null)]
	[InlineData(" set session-key outbound ah 300 2222222222222222222222222222222222222222", " set session-key outbound ah 300 <redacted>", "2222222222222222222222222222222222222222", null)]
	[InlineData(" set session-key inbound ah 300 9876543210987654321098765432109876543210", " set session-key inbound ah 300 <redacted>", "9876543210987654321098765432109876543210", null)]
	[InlineData(" set session-key outbound ah 300 fedcbafedcbafedcbafedcbafedcbafedcbafedc", " set session-key outbound ah 300 <redacted>", "fedcbafedcbafedcbafedcbafedcbafedcbafedc", null)]
	[InlineData(" set session-key inbound esp 300 cipher 0123456789012345 authenticator 0000111122223333444455556666777788889999", " set session-key inbound esp 300 cipher <redacted> authenticator <redacted>", "0123456789012345", "0000111122223333444455556666777788889999")]
	[InlineData(" set session-key outbound esp 300 cipher abcdefabcdefabcd authenticator 9999888877776666555544443333222211110000", " set session-key outbound esp 300 cipher <redacted> authenticator <redacted>", "abcdefabcdefabcd", "9999888877776666555544443333222211110000")]
	[InlineData(" set session-key inbound ah 256 98765432109876549876543210987654", " set session-key inbound ah 256 <redacted>", "98765432109876549876543210987654", null)]
	[InlineData(" set session-key outbound ah 256 fedcbafedcbafedcfedcbafedcbafedc", " set session-key outbound ah 256 <redacted>", "fedcbafedcbafedcfedcbafedcbafedc", null)]
	[InlineData(" set session-key inbound esp 256 cipher 0123456789012345", " set session-key inbound esp 256 cipher <redacted>", "0123456789012345", null)]
	[InlineData(" set session-key outbound esp 256 cipher abcdefabcdefabcd", " set session-key outbound esp 256 cipher <redacted>", "abcdefabcdefabcd", null)]
	[InlineData(" set session-key inbound ah 256 010203040506070809010203040506070809010203040506070809", " set session-key inbound ah 256 <redacted>", "010203040506070809010203040506070809010203040506070809", null)]
	[InlineData(" set session-key outbound ah 256 010203040506070809010203040506070809010203040506070809", " set session-key outbound ah 256 <redacted>", "010203040506070809010203040506070809010203040506070809", null)]
	[InlineData("Device(config-crypto-m)# set session-key inbound ah 256 98765432109876549876543210987654", "Device(config-crypto-m)# set session-key inbound ah 256 <redacted>", "98765432109876549876543210987654", null)]
	[InlineData("set session-key inbound ah 1631532061 74353698822494650663329589937693", "set session-key inbound ah 1631532061 <redacted>", "74353698822494650663329589937693", null)]
	[InlineData("set session-key inbound esp 1771900421 cipher 799479494599315713206965743872311481573994372323", "set session-key inbound esp 1771900421 cipher <redacted>", "799479494599315713206965743872311481573994372323", null)]
	[InlineData("set session-key outbound esp 1658435903 cipher 912193353585357311806395978334388155793849992803", "set session-key outbound esp 1658435903 cipher <redacted>", "912193353585357311806395978334388155793849992803", null)]
	[InlineData(" set session-key inbound esp 400 cipher 0123456789abcdef authenticator 00112233445566778899aabbccddeeff00112233", " set session-key inbound esp 400 cipher <redacted> authenticator <redacted>", "0123456789abcdef", "00112233445566778899aabbccddeeff00112233")]
	[InlineData(" set session-key outbound ah 512 ABCDEF0123456789ABCDEF0123456789ABCDEF01", " set session-key outbound ah 512 <redacted>", "ABCDEF0123456789ABCDEF0123456789ABCDEF01", null)]
	[InlineData(" set session-key inbound ah 256 2562562562562562", " set session-key inbound ah 256 <redacted>", "2562562562562562", null)]
	[InlineData(" set session-key outbound esp 4294967295 cipher 0123456789abcdef authenticator 0123456789abcdef0123456789abcdef01234567", " set session-key outbound esp 4294967295 cipher <redacted> authenticator <redacted>", "0123456789abcdef", "0123456789abcdef0123456789abcdef01234567")]
	[InlineData(" set session-key inbound ah 256 00000000000000000000000000000000", " set session-key inbound ah 256 <redacted>", "00000000000000000000000000000000", null)]
	[InlineData("set session-key inbound esp 1771900421 authentication 0000111122223333444455556666777788889999", "set session-key inbound esp 1771900421 authentication <redacted>", "0000111122223333444455556666777788889999", null)]
	[InlineData(" set session-key outbound esp 700 cipher aaaaaaaaaaaaaaaa authenticator aaaaaaaaaaaaaaaa", " set session-key outbound esp 700 cipher <redacted> authenticator <redacted>", "aaaaaaaaaaaaaaaa", "aaaaaaaaaaaaaaaa")]
	[InlineData(" set session-key inbound esp 300 authenticator 0000111122223333444455556666777788889999", " set session-key inbound esp 300 authenticator <redacted>", "0000111122223333444455556666777788889999", null)]
	[InlineData(" set session-key outbound esp 310 cipher sd23r9skd0fi3as authenticator sfd23408imi9yn", " set session-key outbound esp 310 cipher <redacted> authenticator <redacted>", "sd23r9skd0fi3as", "sfd23408imi9yn")]
	[InlineData(" set session-key inbound ah 310 key 0x0123456789abcdef0123456789abcdef", " set session-key inbound ah 310 key <redacted>", "0x0123456789abcdef0123456789abcdef", null)]
	public void SessionKeyLine_MasksEveryKeyAndOnlyTheKeys(string line, string expected, string firstSecret, string? secondSecret)
	{
		// Arrange
		Regex regex = SessionKeyRule().Regex;
		string[] expectedSecrets = secondSecret is null ? [firstSecret] : [firstSecret, secondSecret];

		// Act
		Match match = regex.Match(line);
		string masked = MaskSecrets(regex, line);
		string again = MaskSecrets(regex, masked);
		string redacted = ConfigRedactor.Redact(line);

		// Assert
		Assert.True(match.Success);
		Assert.Equal(expectedSecrets, Secrets(match));
		Assert.Equal(expected, masked);
		Assert.Equal(masked, again);
		foreach (string secret in expectedSecrets)
		{
			Assert.DoesNotContain(secret, redacted, StringComparison.Ordinal);
		}

		Assert.Contains(ConfigRedactor.MASK, redacted, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the expression of the rule does not match a line that is not a session key line: the neighbouring lines of a crypto map entry, other commands with an SPI and a key, text that only mentions the
	/// command, a word that merely starts like a keyword, a direction or protocol the command does not have, the removal form, and a line that has the keywords but no key.
	/// </summary>
	/// <param name="line">The configuration line.</param>
	[Theory]
	[InlineData("crypto map mymap 10 ipsec-manual")]
	[InlineData(" set peer 10.0.0.1")]
	[InlineData(" set transform-set someset")]
	[InlineData("crypto ipsec transform-set someset ah-sha-hmac esp-des esp-sha-hmac")]
	[InlineData(" match address 101")]
	[InlineData("ipv6 ospf authentication ipsec spi 500 md5 1234567890ABCDEF1234567890ABCDEF")]
	[InlineData("area 0 authentication ipsec spi 1000 md5 1234567890ABCDEF1234567890ABCDEF")]
	[InlineData("Crypto Map \"multi-peer\" 20 ipsec-manual")]
	[InlineData("key: 010203040506070809010203040506070809010203040506070809,")]
	[InlineData("  authenticator 0000111122223333444455556666777788889999")]
	[InlineData(" set session-key inbound ah 256")]
	[InlineData("no set session-key inbound esp")]
	[InlineData(" description rotate session-key quarterly")]
	[InlineData(" set session-keys inbound ah 256 0123456789abcdef")]
	[InlineData(" set session-key sideways ah 256 0123456789abcdef")]
	[InlineData(" set session-key inbound gcm 256 0123456789abcdef")]
	[InlineData(" set session-key inbound ah 256 key")]
	[InlineData(" reset session-key inbound ah 256 0123456789abcdef")]
	public void Rule_LineThatIsNotASessionKeyLine_DoesNotMatch(string line)
	{
		// Arrange
		Regex regex = SessionKeyRule().Regex;

		// Act
		bool matched = regex.IsMatch(line);

		// Assert
		Assert.False(matched);
	}

	/// <summary>
	/// Verifies that a very long line is handled within the match timeout of the rule: a key token longer than the bound of the expression is captured up to that bound (512 characters), and a long run of look-alike words or
	/// blanks is not a match.
	/// </summary>
	[Fact]
	public void Rule_VeryLongLines_FinishWithinTheTimeout()
	{
		// Arrange
		Regex regex = SessionKeyRule().Regex;
		string longKey = " set session-key inbound esp 256 cipher " + new string('a', 20_000);
		string repeatedWords = string.Concat(Enumerable.Repeat("set ", 50_000));
		string repeatedKeyword = string.Concat(Enumerable.Repeat("set session-key ", 12_000));
		string longBlanks = "set" + new string(' ', 200_000) + "x";

		// Act
		Match keyMatch = regex.Match(longKey);
		bool wordsMatched = regex.IsMatch(repeatedWords);
		bool keywordMatched = regex.IsMatch(repeatedKeyword);
		bool blanksMatched = regex.IsMatch(longBlanks);

		// Assert
		Assert.True(keyMatch.Success);
		Assert.Equal(512, keyMatch.Groups["secret"].Length);
		Assert.False(wordsMatched);
		Assert.False(keywordMatched);
		Assert.False(blanksMatched);
	}
}
