// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the secrets of a session and the token-aware scrubber that keeps them out of logs, session text, and exception text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretScrubberTests
{
	private const string MASK = SecretSet.MASK;

	/// <summary>
	/// Verifies that a long secret is masked wherever it occurs, even inside another word.
	/// </summary>
	[Fact]
	public void Scrub_WithALongSecret_MasksItAnywhere()
	{
		// Arrange
		SecretSet secrets = new("login-p4ssword", null);

		// Act
		string result = secrets.Scrub("user typed login-p4ssword and xlogin-p4sswordx");

		// Assert
		Assert.Equal($"user typed {MASK} and x{MASK}x", result);
	}

	/// <summary>
	/// Verifies that a short secret is masked as a whole token and kept inside a longer word.
	/// </summary>
	[Fact]
	public void Scrub_WithAShortSecret_MasksTheTokenAndKeepsItInsideAWord()
	{
		// Arrange
		SecretSet secrets = new("abc", null);

		// Act
		string result = secrets.Scrub("abc table abc, (abc) abcd xabc abc_ abc");

		// Assert
		Assert.Equal($"{MASK} table {MASK}, ({MASK}) abcd xabc abc_ {MASK}", result);
	}

	/// <summary>
	/// Verifies that a secret shorter than the minimum is never masked, so it cannot mangle ordinary text.
	/// </summary>
	[Fact]
	public void Scrub_WithASecretBelowTheMinimumLength_LeavesTheTextAlone()
	{
		// Arrange
		SecretSet secrets = new("ab", "x");

		// Act
		string result = secrets.Scrub("ab x ab x");

		// Assert
		Assert.Equal("ab x ab x", result);
		Assert.True(secrets.IsEmpty);
	}

	/// <summary>
	/// Verifies that a secret that starts or ends with a symbol is bounded only on its word side.
	/// </summary>
	[Fact]
	public void Scrub_WithASecretThatEndsInASymbol_NeedsNoBoundaryOnThatSide()
	{
		// Arrange
		SecretSet secrets = new("pw!", null);

		// Act
		string result = secrets.Scrub("pw!x pw! xpw! (pw!)");

		// Assert
		Assert.Equal($"{MASK}x {MASK} xpw! ({MASK})", result);
	}

	/// <summary>
	/// Verifies that overlapping secrets are masked as one run and that the longer one is not left half visible.
	/// </summary>
	[Fact]
	public void Scrub_WithOverlappingSecrets_MasksOneRun()
	{
		// Arrange
		SecretSet secrets = new("hunter2-extended", "hunter2-ex");

		// Act
		string result = secrets.Scrub("say hunter2-extended now");

		// Assert
		Assert.Equal($"say {MASK} now", result);
		Assert.DoesNotContain("tended", result, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two secrets that touch are masked as one run, and that two apart are masked separately.
	/// </summary>
	[Fact]
	public void Scrub_WithAdjacentAndSeparateSecrets_MasksEachRun()
	{
		// Arrange
		SecretSet secrets = new("firstsecret", "secondsecret");

		// Act
		string result = secrets.Scrub("firstsecretsecondsecret and secondsecret / firstsecret");

		// Assert
		Assert.Equal($"{MASK} and {MASK} / {MASK}", result);
	}

	/// <summary>
	/// Verifies that every occurrence on every line of a multi-line text is masked.
	/// </summary>
	[Fact]
	public void Scrub_WithMultilineText_MasksEveryLine()
	{
		// Arrange
		SecretSet secrets = new("s3cretvalue", null);

		// Act
		string result = secrets.Scrub("line one s3cretvalue\r\nline two\r\ns3cretvalue at the start\r\nend s3cretvalue");

		// Assert
		Assert.Equal($"line one {MASK}\r\nline two\r\n{MASK} at the start\r\nend {MASK}", result);
	}

	/// <summary>
	/// Verifies that a secret that holds a line break is found as it is.
	/// </summary>
	[Fact]
	public void Scrub_WithASecretThatHoldsALineBreak_MasksIt()
	{
		// Arrange
		SecretSet secrets = new("first-line\nsecond-line", null);

		// Act
		string result = secrets.Scrub("x first-line\nsecond-line y");

		// Assert
		Assert.Equal($"x {MASK} y", result);
	}

	/// <summary>
	/// Verifies that null and empty text scrub to the empty string and that text without a secret is returned unchanged.
	/// </summary>
	[Fact]
	public void Scrub_WithNullEmptyOrCleanText_ReturnsTheTextOrEmpty()
	{
		// Arrange
		SecretSet secrets = new("s3cretvalue", null);
		const string clean = "nothing to hide here";

		// Act and Assert
		Assert.Equal(string.Empty, secrets.Scrub(null));
		Assert.Equal(string.Empty, secrets.Scrub(string.Empty));
		Assert.Same(clean, secrets.Scrub(clean));
	}

	/// <summary>
	/// Verifies that the mask does not tell how long the secret was.
	/// </summary>
	[Fact]
	public void Scrub_WithSecretsOfDifferentLengths_UsesOneMask()
	{
		// Arrange
		SecretSet secrets = new("short1", "a-much-longer-secret-value");

		// Act
		string result = secrets.Scrub("short1 a-much-longer-secret-value");

		// Assert
		Assert.Equal($"{MASK} {MASK}", result);
	}

	/// <summary>
	/// Verifies that a registered secret is never left in the text, for a seeded set of generated texts and secrets.
	/// </summary>
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the generated cases repeatable; nothing here is security sensitive.")]
	[Fact]
	public void Scrub_WithGeneratedTexts_NeverLeavesARegisteredSecretAsAToken()
	{
		// Arrange
		Random random = new(20261016);
		const string alphabet = "abcdefgh ,.:;()[]-_\n";

		for (int round = 0; round < 300; round++)
		{
			string secret = string.Concat(Enumerable.Range(0, random.Next(3, 14)).Select(_ => "pqrstuvw"[random.Next(8)]));
			SecretSet secrets = new(secret, null);
			string noise = string.Concat(Enumerable.Range(0, random.Next(0, 60)).Select(_ => alphabet[random.Next(alphabet.Length)]));
			string text = noise + " " + secret + " " + noise + secret;

			// Act
			string result = secrets.Scrub(text);

			// Assert
			Assert.DoesNotContain(" " + secret + " ", result, StringComparison.Ordinal);
			Assert.Contains(MASK, result, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that the password keeps its trailing white space and the enable secret loses it, and that both get the Enter sequence.
	/// </summary>
	[Fact]
	public void TextToType_AppendsTheReturnSequenceAndTrimsOnlyThePrivilegedModeSecret()
	{
		// Arrange
		SecretSet secrets = new("pass word ", "s3cret  ");

		// Act
		string password = secrets.TextToType(DriverSecret.Password, "\n");
		string enable = secrets.TextToType(DriverSecret.PrivilegedModeSecret, "\r\n");

		// Assert
		Assert.Equal("pass word \n", password);
		Assert.Equal("s3cret\r\n", enable);
		Assert.True(secrets.Has(DriverSecret.Password));
		Assert.True(secrets.Has(DriverSecret.PrivilegedModeSecret));
	}

	/// <summary>
	/// Verifies that a missing secret is a failure and nothing is typed: an empty answer to a password prompt can lock an account.
	/// </summary>
	[Fact]
	public void TextToType_WithoutTheSecret_ThrowsAnAuthenticationFailureThatNamesTheKindOnly()
	{
		// Arrange
		SecretSet secrets = new("login-p4ssword", null);

		// Act
		DeviceAuthenticationException exception = Assert.Throws<DeviceAuthenticationException>(() => secrets.TextToType(DriverSecret.PrivilegedModeSecret, "\n"));

		// Assert
		Assert.Contains("enable secret", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("login-p4ssword", exception.Message, StringComparison.Ordinal);
		Assert.False(secrets.Has(DriverSecret.PrivilegedModeSecret));
	}

	/// <summary>
	/// Verifies that the set never exposes its values through its string form.
	/// </summary>
	[Fact]
	public void ToString_NeverShowsTheSecrets()
	{
		// Arrange
		SecretSet secrets = new("login-p4ssword", "s3cretvalue", ["passphrase-1"]);

		// Act
		string text = secrets.ToString();

		// Assert
		Assert.DoesNotContain("login-p4ssword", text, StringComparison.Ordinal);
		Assert.DoesNotContain("s3cretvalue", text, StringComparison.Ordinal);
		Assert.DoesNotContain("passphrase-1", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that extra values, such as a key passphrase, are scrubbed although they cannot be typed.
	/// </summary>
	[Fact]
	public void Scrub_WithAnExtraValue_MasksItAndTheValueIsNotTypable()
	{
		// Arrange
		SecretSet secrets = new(null, null, ["key-passphrase-1"]);

		// Act
		string result = secrets.Scrub("error with key-passphrase-1 in text");

		// Assert
		Assert.Equal($"error with {MASK} in text", result);
		Assert.False(secrets.Has(DriverSecret.Password));
	}
}
