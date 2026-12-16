// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

public sealed partial class ConfigRedactorTests
{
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
}
