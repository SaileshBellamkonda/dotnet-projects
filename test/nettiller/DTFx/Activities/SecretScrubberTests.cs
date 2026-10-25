// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for <see cref="SecretScrubber"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretScrubberTests
{
	#region Scrub

	/// <summary>
	/// Verifies that every occurrence of a secret is replaced.
	/// </summary>
	[Fact]
	public void Scrub_RemovesEveryOccurrence()
	{
		// Arrange
		SecretScrubber scrubber = new(["hunter2-secret"]);

		// Act
		string? result = scrubber.Scrub("login hunter2-secret then again hunter2-secret.");

		// Assert
		Assert.Equal("login *** then again ***.", result);
	}

	/// <summary>
	/// Verifies that the longest secret is removed first, so a secret that contains another is removed as a whole.
	/// </summary>
	[Fact]
	public void Scrub_OverlappingSecrets_RemovesLongestFirst()
	{
		// Arrange
		SecretScrubber scrubber = new(["pass1234", "pass1234-extended"]);

		// Act
		string? result = scrubber.Scrub("value=pass1234-extended");

		// Assert
		Assert.Equal("value=***", result);
	}

	/// <summary>
	/// Verifies that null and empty secrets are ignored and cannot corrupt text.
	/// </summary>
	[Fact]
	public void Scrub_IgnoresNullAndEmptySecrets()
	{
		// Arrange
		SecretScrubber scrubber = new([null, string.Empty]);

		// Act
		string? result = scrubber.Scrub("text stays");

		// Assert
		Assert.True(scrubber.IsEmpty);
		Assert.Equal("text stays", result);
	}

	/// <summary>
	/// Verifies that a secret of one to three characters is masked when it is echoed as a whole token, at the start, in the middle and at the end of the text and next to punctuation.
	/// </summary>
	/// <param name="secret">The short secret.</param>
	[Theory]
	[InlineData("a")]
	[InlineData("ab")]
	[InlineData("abc")]
	public void Scrub_ShortSecretEchoedAsAWholeToken_IsMasked(string secret)
	{
		// Arrange
		SecretScrubber scrubber = new([secret]);

		// Act
		string? alone = scrubber.Scrub(secret);
		string? sentence = scrubber.Scrub($"the password is {secret}.");
		string? pair = scrubber.Scrub($"user=admin;pw={secret}, again {secret}");

		// Assert
		Assert.False(scrubber.IsEmpty);
		Assert.Equal("***", alone);
		Assert.Equal("the password is ***.", sentence);
		Assert.Equal("user=admin;pw=***, again ***", pair);
	}

	/// <summary>
	/// Verifies that a short secret is left alone inside a longer word, and next to a digit or an underscore, so unrelated text is not mangled.
	/// </summary>
	/// <param name="secret">The short secret.</param>
	/// <param name="text">The text that holds the secret only inside longer words.</param>
	[Theory]
	[InlineData("ab", "table abc cab _ab ab_ 1ab ab1 label")]
	[InlineData("abc", "abcd xabc abc_x 7abc fabcb")]
	[InlineData("a", "a1 1a _a a_ cat banana")]
	public void Scrub_ShortSecretInsideALongerWord_IsLeftAlone(string secret, string text)
	{
		// Arrange
		SecretScrubber scrubber = new([secret]);

		// Act
		string? result = scrubber.Scrub(text);

		// Assert
		Assert.Equal(text, result);
	}

	/// <summary>
	/// Verifies that a short secret that is a token is masked while the same characters inside a word of the same text are not.
	/// </summary>
	[Fact]
	public void Scrub_ShortSecretAsATokenAndInsideAWord_MasksOnlyTheToken()
	{
		// Arrange
		SecretScrubber scrubber = new(["ab"]);

		// Act
		string? result = scrubber.Scrub("table ab cab ab");

		// Assert
		Assert.Equal("table *** cab ***", result);
	}

	/// <summary>
	/// Verifies that a short secret inside a longer secret is masked with the longer secret, as one run.
	/// </summary>
	[Fact]
	public void Scrub_ShortSecretInsideALongerSecret_IsMaskedWithTheLongerSecret()
	{
		// Arrange
		SecretScrubber scrubber = new(["ab", "ab-cd-ef"]);

		// Act
		string? result = scrubber.Scrub("ab-cd-ef and ab");

		// Assert
		Assert.Equal("*** and ***", result);
	}

	/// <summary>
	/// Verifies that a secret of exactly the minimum length is scrubbed.
	/// </summary>
	[Fact]
	public void Scrub_MinimumLengthSecret_IsScrubbed()
	{
		// Arrange
		SecretScrubber scrubber = new(["abcd"]);

		// Act
		string? result = scrubber.Scrub("xabcdx");

		// Assert
		Assert.Equal("x***x", result);
	}

	/// <summary>
	/// Verifies that null and empty text pass through.
	/// </summary>
	[Fact]
	public void Scrub_NullAndEmptyText_PassThrough()
	{
		// Arrange
		SecretScrubber scrubber = new(["some-secret"]);

		// Act and Assert
		Assert.Null(scrubber.Scrub(null));
		Assert.Equal(string.Empty, scrubber.Scrub(string.Empty));
	}

	/// <summary>
	/// Verifies that the replacement is ordinal and case sensitive.
	/// </summary>
	[Fact]
	public void Scrub_IsCaseSensitive()
	{
		// Arrange
		SecretScrubber scrubber = new(["CaseSecret"]);

		// Act
		string? result = scrubber.Scrub("casesecret CaseSecret");

		// Assert
		Assert.Equal("casesecret ***", result);
	}

	/// <summary>
	/// Verifies that a multi-line secret is scrubbed as a whole and line by line, even with different line endings.
	/// </summary>
	[Fact]
	public void Scrub_MultiLineSecret_ScrubsBodyLines()
	{
		// Arrange
		const string PEM = "-----BEGIN KEY-----\nMIIEvQIBADANBgkqhkiG9w0B\nAQEFAASCBKcwggSjAgEAAoIBAQC7\n-----END KEY-----";
		SecretScrubber scrubber = new([PEM]);

		// Act
		string? result = scrubber.Scrub("log: MIIEvQIBADANBgkqhkiG9w0B and AQEFAASCBKcwggSjAgEAAoIBAQC7 leaked");

		// Assert
		Assert.Equal("log: *** and *** leaked", result);
	}

	/// <summary>
	/// Verifies that a multi-line secret is also scrubbed in its escaped form, with the two characters backslash and n instead of each line break (and backslash, r, backslash, n for a carriage return and a line feed).
	/// </summary>
	/// <param name="lineBreak">The line break of the secret.</param>
	/// <param name="escaped">The escaped form of the line break in the text.</param>
	[Theory]
	[InlineData("\n", "\\n")]
	[InlineData("\r\n", "\\r\\n")]
	public void Scrub_MultiLineSecretInItsEscapedForm_IsScrubbedAsAWhole(string lineBreak, string escaped)
	{
		// Arrange
		string[] lines = ["-----BEGIN KEY-----", "MIIEvQIBADANBgkqhkiG9w0B", "AQEFAASCBKcwggSjAgEAAoIBAQC7", "-----END KEY-----"];
		SecretScrubber scrubber = new([string.Join(lineBreak, lines)]);

		// Act
		string? result = scrubber.Scrub($"{{\"key\":\"{string.Join(escaped, lines)}\"}}");

		// Assert
		Assert.Equal("{\"key\":\"***\"}", result);
	}

	/// <summary>
	/// Verifies that the escaped form of a multi-line secret that is itself shorter than four characters is masked.
	/// </summary>
	[Fact]
	public void Scrub_ShortMultiLineSecretInItsEscapedForm_IsMasked()
	{
		// Arrange
		SecretScrubber scrubber = new(["a\nb"]);

		// Act
		string? result = scrubber.Scrub("echo a\\nb done");

		// Assert
		Assert.Equal("echo *** done", result);
	}

	/// <summary>
	/// Verifies that a multi-line secret is scrubbed in its unwrapped form: the body of the key with every line break removed, with or without the BEGIN and END lines, and for either kind of line break.
	/// </summary>
	/// <param name="lineBreak">The line break of the secret.</param>
	[Theory]
	[InlineData("\n")]
	[InlineData("\r\n")]
	public void Scrub_MultiLineSecretUnwrapped_IsScrubbedAsOneRun(string lineBreak)
	{
		// Arrange
		string[] lines = ["-----BEGIN KEY-----", "MIIEvQIBADANBgkqhkiG9w0B", "AQEFAASCBKcwggSjAgEAAoIBAQC7", "-----END KEY-----"];
		SecretScrubber scrubber = new([string.Join(lineBreak, lines)]);

		// Act
		string? body = scrubber.Scrub("x MIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQC7 y");
		string? withArmor = scrubber.Scrub("x -----BEGIN KEY-----MIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQC7-----END KEY----- y");

		// Assert
		Assert.Equal("x *** y", body);
		Assert.Equal("x *** y", withArmor);
	}

	/// <summary>
	/// Verifies that a multi-line secret that the text wraps at another width than the secret does is scrubbed as one run, and that the text around the run is kept.
	/// </summary>
	[Fact]
	public void Scrub_MultiLineSecretRewrappedAtAnotherWidth_IsScrubbedAsOneRun()
	{
		// Arrange
		const string PEM = "-----BEGIN KEY-----\nMIIEvQIBADANBgkqhkiG9w0B\nAQEFAASCBKcwggSjAgEAAoIBAQC7\n-----END KEY-----";
		SecretScrubber scrubber = new([PEM]);

		// Act
		string? result = scrubber.Scrub("before\nMIIEvQIBAD\nANBgkqhkiG\n9w0BAQEFAA\nSCBKcwggSj\nAgEAAoIBAQ\nC7\nafter");

		// Assert
		Assert.Equal("before\n***\nafter", result);
	}

	/// <summary>
	/// Verifies that text which holds no part of a multi-line secret is returned as it is, line breaks included.
	/// </summary>
	[Fact]
	public void Scrub_UnrelatedMultiLineText_IsUnchanged()
	{
		// Arrange
		SecretScrubber scrubber = new(["-----BEGIN KEY-----\nMIIEvQIBADANBgkqhkiG9w0B\nAQEFAASCBKcwggSjAgEAAoIBAQC7\n-----END KEY-----"]);

		// Act
		string? result = scrubber.Scrub("one\r\ntwo\nthree");

		// Assert
		Assert.Equal("one\r\ntwo\nthree", result);
	}

	#endregion

	#region FromOptions

	/// <summary>
	/// Verifies that every secret held by the Core options is scrubbed.
	/// </summary>
	[Fact]
	public void FromOptions_CoversEverySecret()
	{
		// Arrange
		NetTillerOptions options = TestHarness.CoreOptions(o =>
		{
			o.PrivateKeyPassphrase = "key-passphrase-1";
		});
		SecretScrubber scrubber = SecretScrubber.FromOptions(options);

		// Act
		string? result = scrubber.Scrub($"{TestHarness.PASSWORD}|{TestHarness.ENABLE_SECRET}|key-passphrase-1|automation");

		// Assert
		Assert.Equal("***|***|***|automation", result);
	}

	/// <summary>
	/// Verifies that options without secrets yield an empty scrubber.
	/// </summary>
	[Fact]
	public void FromOptions_WithoutSecrets_IsEmpty()
	{
		// Act
		SecretScrubber scrubber = SecretScrubber.FromOptions(new NetTillerOptions());

		// Assert
		Assert.True(scrubber.IsEmpty);
	}

	#endregion

	#region FromCredentialDomain

	/// <summary>
	/// Verifies that every secret held by the Core options and every secret supplied by the contributors of the domain (a jump host, for example) is scrubbed.
	/// </summary>
	[Fact]
	public void FromCredentialDomain_CoversEverySecret()
	{
		// Arrange
		NetTillerOptions options = TestHarness.CoreOptions(o => o.PrivateKeyPassphrase = "key-passphrase-1");
		FixedSecretsContributor contributor = new("jump-password-1", "jump-private-key-1", "jump-passphrase-1");
		SecretScrubber scrubber = SecretScrubber.FromCredentialDomain(options, [contributor]);

		// Act
		string? result = scrubber.Scrub($"{TestHarness.PASSWORD}|{TestHarness.ENABLE_SECRET}|key-passphrase-1|jump-password-1|jump-private-key-1|jump-passphrase-1|automation");

		// Assert
		Assert.Equal("***|***|***|***|***|***|automation", result);
	}

	/// <summary>
	/// Verifies that the secrets of every contributor are scrubbed, that a contributor which supplies none or only <see langword="null"/> adds nothing, and that the order of the contributors does not matter.
	/// </summary>
	[Fact]
	public void FromCredentialDomain_WithSeveralContributors_ScrubsTheSecretsOfAllOfThem()
	{
		// Arrange
		IEnumerable<ISecretsContributor> contributors = [new FixedSecretsContributor("first-secret-1"), new FixedSecretsContributor(), new FixedSecretsContributor(null, "second-secret-2")];
		SecretScrubber scrubber = SecretScrubber.FromCredentialDomain(TestHarness.CoreOptions(), contributors);

		// Act
		string? result = scrubber.Scrub($"{TestHarness.PASSWORD}|first-secret-1|second-secret-2|automation");

		// Assert
		Assert.Equal("***|***|***|automation", result);
	}

	/// <summary>
	/// Verifies that a domain without contributors (or with contributors that supply no secret) scrubs the Core secrets only.
	/// </summary>
	/// <param name="withContributor">Whether a contributor that supplies no secret is passed; otherwise none is.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void FromCredentialDomain_WithoutSecretsFromContributors_ScrubsTheCoreSecretsOnly(bool withContributor)
	{
		// Arrange
		SecretScrubber scrubber = SecretScrubber.FromCredentialDomain(TestHarness.CoreOptions(), withContributor ? [new FixedSecretsContributor(null, string.Empty)] : null);

		// Act
		string? result = scrubber.Scrub($"{TestHarness.PASSWORD}|{TestHarness.ENABLE_SECRET}|jump-password-1");

		// Assert
		Assert.Equal("***|***|jump-password-1", result);
	}

	/// <summary>
	/// Verifies that a multi-line secret of a contributor is taken whole: the thresholds of the constructor apply to the whole value and to each of its lines, exactly as for a private key of the options.
	/// </summary>
	[Fact]
	public void FromCredentialDomain_WithAMultiLineSecret_ScrubsItAsAWholeAndLineByLine()
	{
		// Arrange
		const string KEY = "-----BEGIN KEY-----\nAAAAB3NzaC1yc2E-line\nshort\n-----END KEY-----";
		SecretScrubber scrubber = SecretScrubber.FromCredentialDomain(new NetTillerOptions(), [new FixedSecretsContributor(KEY)]);

		// Act
		string? whole = scrubber.Scrub($"key {KEY} end");
		string? line = scrubber.Scrub("echo AAAAB3NzaC1yc2E-line and short");

		// Assert
		Assert.Equal("key *** end", whole);
		Assert.Equal("echo *** and short", line);
	}

	/// <summary>
	/// Verifies that the contributors are asked once, when the scrubber is created, and not when it scrubs.
	/// </summary>
	[Fact]
	public void FromCredentialDomain_AsksEachContributorOnce_WhenTheScrubberIsCreated()
	{
		// Arrange
		FixedSecretsContributor contributor = new("created-secret");
		SecretScrubber scrubber = SecretScrubber.FromCredentialDomain(new NetTillerOptions(), [contributor]);

		// Act
		contributor.Secrets = ["later-secret"];
		string? result = scrubber.Scrub("created-secret later-secret");

		// Assert
		Assert.Equal("*** later-secret", result);
		Assert.Equal(1, contributor.Calls);
	}

	/// <summary>
	/// Verifies that options without secrets and contributors without secrets yield an empty scrubber.
	/// </summary>
	[Fact]
	public void FromCredentialDomain_WithoutSecrets_IsEmpty()
	{
		// Act
		SecretScrubber scrubber = SecretScrubber.FromCredentialDomain(new NetTillerOptions(), [new FixedSecretsContributor()]);

		// Assert
		Assert.True(scrubber.IsEmpty);
	}

	/// <summary>
	/// Verifies that the Core options are required.
	/// </summary>
	[Fact]
	public void FromCredentialDomain_WithNullOptions_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => SecretScrubber.FromCredentialDomain(null!, [new FixedSecretsContributor()]));
	}

	/// <summary>
	/// Verifies that an exception of a contributor reaches the caller instead of leaving the domain with a scrubber that lacks its secrets.
	/// </summary>
	[Fact]
	public void FromCredentialDomain_WhenAContributorThrows_TheExceptionReachesTheCaller()
	{
		// Act and Assert
		Assert.Throws<InvalidOperationException>(() => SecretScrubber.FromCredentialDomain(new NetTillerOptions(), [new ThrowingSecretsContributor()]));
	}

	private sealed class ThrowingSecretsContributor : ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets() => throw new InvalidOperationException("The options could not be read.");
	}

	#endregion
}
