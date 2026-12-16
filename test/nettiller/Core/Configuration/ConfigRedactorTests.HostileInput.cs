// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

public sealed partial class ConfigRedactorTests
{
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
