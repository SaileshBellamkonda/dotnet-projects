// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="SecretMasker.ForCredentialDomain"/>, the masker of the results and failures of an operation. The cases are the behaviour that the step and activity layers had with a scrubber of their own before
/// the masker moved into the core, so none of them may let more of a secret through than it did.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CredentialDomainMaskerTests
{
	private const string PASSWORD = "Passw0rd-Value-1";

	private const string ENABLE_SECRET = "Enable-Secret-Value-1";

	private const string KEY = "-----BEGIN KEY-----\nMIIEvQIBADANBgkqhkiG9w0B\nAQEFAASCBKcwggSjAgEAAoIBAQC7\n-----END KEY-----";

	#region Mask

	/// <summary>
	/// Verifies that every occurrence of a secret is replaced.
	/// </summary>
	[Fact]
	public void Mask_RemovesEveryOccurrence()
	{
		// Arrange
		SecretMasker masker = Of("hunter2-secret");

		// Act
		string result = masker.Mask("login hunter2-secret then again hunter2-secret.");

		// Assert
		Assert.Equal("login *** then again ***.", result);
	}

	/// <summary>
	/// Verifies that the longest secret is removed first, so a secret that contains another is removed as a whole.
	/// </summary>
	[Fact]
	public void Mask_OverlappingSecrets_RemovesLongestFirst()
	{
		// Arrange
		SecretMasker masker = Of("pass1234", "pass1234-extended");

		// Act
		string result = masker.Mask("value=pass1234-extended");

		// Assert
		Assert.Equal("value=***", result);
	}

	/// <summary>
	/// Verifies that null and empty secrets are ignored and cannot corrupt text.
	/// </summary>
	[Fact]
	public void Mask_IgnoresNullAndEmptySecrets()
	{
		// Arrange
		SecretMasker masker = Of(null, string.Empty);

		// Act
		string result = masker.Mask("text stays");

		// Assert
		Assert.True(masker.IsEmpty);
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
	public void Mask_ShortSecretEchoedAsAWholeToken_IsMasked(string secret)
	{
		// Arrange
		SecretMasker masker = Of(secret);

		// Act
		string alone = masker.Mask(secret);
		string sentence = masker.Mask($"the password is {secret}.");
		string pair = masker.Mask($"user=admin;pw={secret}, again {secret}");

		// Assert
		Assert.False(masker.IsEmpty);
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
	public void Mask_ShortSecretInsideALongerWord_IsLeftAlone(string secret, string text)
	{
		// Arrange
		SecretMasker masker = Of(secret);

		// Act
		string result = masker.Mask(text);

		// Assert
		Assert.Equal(text, result);
	}

	/// <summary>
	/// Verifies that a short secret that is a token is masked while the same characters inside a word of the same text are not.
	/// </summary>
	[Fact]
	public void Mask_ShortSecretAsATokenAndInsideAWord_MasksOnlyTheToken()
	{
		// Arrange
		SecretMasker masker = Of("ab");

		// Act
		string result = masker.Mask("table ab cab ab");

		// Assert
		Assert.Equal("table *** cab ***", result);
	}

	/// <summary>
	/// Verifies that a short secret inside a longer secret is masked with the longer secret, as one run.
	/// </summary>
	[Fact]
	public void Mask_ShortSecretInsideALongerSecret_IsMaskedWithTheLongerSecret()
	{
		// Arrange
		SecretMasker masker = Of("ab", "ab-cd-ef");

		// Act
		string result = masker.Mask("ab-cd-ef and ab");

		// Assert
		Assert.Equal("*** and ***", result);
	}

	/// <summary>
	/// Verifies that a secret of exactly the minimum length is scrubbed.
	/// </summary>
	[Fact]
	public void Mask_MinimumLengthSecret_IsScrubbed()
	{
		// Arrange
		SecretMasker masker = Of("abcd");

		// Act
		string result = masker.Mask("xabcdx");

		// Assert
		Assert.Equal("x***x", result);
	}

	/// <summary>
	/// Verifies that null and empty text pass through.
	/// </summary>
	[Fact]
	public void Mask_NullAndEmptyText_PassThrough()
	{
		// Arrange
		SecretMasker masker = Of("some-secret");

		// Act and Assert
		Assert.Equal(string.Empty, masker.Mask(null));
		Assert.Equal(string.Empty, masker.Mask(string.Empty));
	}

	/// <summary>
	/// Verifies that the replacement is ordinal and case sensitive.
	/// </summary>
	[Fact]
	public void Mask_IsCaseSensitive()
	{
		// Arrange
		SecretMasker masker = Of("CaseSecret");

		// Act
		string result = masker.Mask("casesecret CaseSecret");

		// Assert
		Assert.Equal("casesecret ***", result);
	}

	/// <summary>
	/// Verifies that a multi-line secret is scrubbed as a whole and line by line, even with different line endings.
	/// </summary>
	[Fact]
	public void Mask_MultiLineSecret_ScrubsBodyLines()
	{
		// Arrange
		const string PEM = "-----BEGIN KEY-----\nMIIEvQIBADANBgkqhkiG9w0B\nAQEFAASCBKcwggSjAgEAAoIBAQC7\n-----END KEY-----";
		SecretMasker masker = Of(PEM);

		// Act
		string result = masker.Mask("log: MIIEvQIBADANBgkqhkiG9w0B and AQEFAASCBKcwggSjAgEAAoIBAQC7 leaked");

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
	public void Mask_MultiLineSecretInItsEscapedForm_IsScrubbedAsAWhole(string lineBreak, string escaped)
	{
		// Arrange
		string[] lines = ["-----BEGIN KEY-----", "MIIEvQIBADANBgkqhkiG9w0B", "AQEFAASCBKcwggSjAgEAAoIBAQC7", "-----END KEY-----"];
		SecretMasker masker = Of(string.Join(lineBreak, lines));

		// Act
		string result = masker.Mask($"{{\"key\":\"{string.Join(escaped, lines)}\"}}");

		// Assert
		Assert.Equal("{\"key\":\"***\"}", result);
	}

	/// <summary>
	/// Verifies that the escaped form of a multi-line secret that is itself shorter than four characters is masked.
	/// </summary>
	[Fact]
	public void Mask_ShortMultiLineSecretInItsEscapedForm_IsMasked()
	{
		// Arrange
		SecretMasker masker = Of("a\nb");

		// Act
		string result = masker.Mask("echo a\\nb done");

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
	public void Mask_MultiLineSecretUnwrapped_IsScrubbedAsOneRun(string lineBreak)
	{
		// Arrange
		string[] lines = ["-----BEGIN KEY-----", "MIIEvQIBADANBgkqhkiG9w0B", "AQEFAASCBKcwggSjAgEAAoIBAQC7", "-----END KEY-----"];
		SecretMasker masker = Of(string.Join(lineBreak, lines));

		// Act
		string body = masker.Mask("x MIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQC7 y");
		string withArmor = masker.Mask("x -----BEGIN KEY-----MIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQC7-----END KEY----- y");

		// Assert
		Assert.Equal("x *** y", body);
		Assert.Equal("x *** y", withArmor);
	}

	/// <summary>
	/// Verifies that a multi-line secret that the text wraps at another width than the secret does is scrubbed as one run, and that the text around the run is kept.
	/// </summary>
	[Fact]
	public void Mask_MultiLineSecretRewrappedAtAnotherWidth_IsScrubbedAsOneRun()
	{
		// Arrange
		const string PEM = "-----BEGIN KEY-----\nMIIEvQIBADANBgkqhkiG9w0B\nAQEFAASCBKcwggSjAgEAAoIBAQC7\n-----END KEY-----";
		SecretMasker masker = Of(PEM);

		// Act
		string result = masker.Mask("before\nMIIEvQIBAD\nANBgkqhkiG\n9w0BAQEFAA\nSCBKcwggSj\nAgEAAoIBAQ\nC7\nafter");

		// Assert
		Assert.Equal("before\n***\nafter", result);
	}

	/// <summary>
	/// Verifies that text which holds no part of a multi-line secret is returned as it is, line breaks included.
	/// </summary>
	[Fact]
	public void Mask_UnrelatedMultiLineText_IsUnchanged()
	{
		// Arrange
		SecretMasker masker = Of("-----BEGIN KEY-----\nMIIEvQIBADANBgkqhkiG9w0B\nAQEFAASCBKcwggSjAgEAAoIBAQC7\n-----END KEY-----");

		// Act
		string result = masker.Mask("one\r\ntwo\nthree");

		// Assert
		Assert.Equal("one\r\ntwo\nthree", result);
	}

	#endregion

	#region Cases pinned before the masker moved into the core

	[Theory]
	[InlineData("abpass1234")]
	[InlineData("pass1234ab")]
	[InlineData("abpass1234ab")]
	[InlineData("pass1234pass1234")]
	[InlineData("pass1234abpass1234")]
	public void Mask_ShortSecretPrintedAgainstALongerOne_LeavesNothingOfEither(string text)
	{
		// Arrange
		SecretMasker masker = Of("ab", "pass1234");

		// Act
		string result = masker.Mask(text);

		// Assert: the long secret is masked first, so the mask beside the short one is a token boundary.
		Assert.Equal(string.Empty, result!.Replace("*", string.Empty, StringComparison.Ordinal));
	}

	[Fact]
	public void Mask_ShortSecretWithAPunctuationEdge_IsMaskedAsAWholeTokenOnly()
	{
		// Arrange
		SecretMasker masker = Of("ab!");

		// Act
		string result = masker.Mask("xab! ab!x ab! (ab!)");

		// Assert
		Assert.Equal("xab! ab!x *** (***)", result);
	}

	[Fact]
	public void Mask_PartlyOverlappingSecrets_LeavesNeitherWhole()
	{
		// Arrange
		SecretMasker masker = Of("abcdefgh", "efghijkl");

		// Act
		string result = masker.Mask("x abcdefghijkl y");

		// Assert
		Assert.DoesNotContain("abcdefgh", result, StringComparison.Ordinal);
		Assert.DoesNotContain("efghijkl", result, StringComparison.Ordinal);
		Assert.StartsWith("x ***", result, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("\n", "\r\n")]
	[InlineData("\r\n", "\n")]
	[InlineData("\n", "\r")]
	public void Mask_MultiLineSecretPrintedWithOtherLineEnds_IsScrubbed(string configured, string printed)
	{
		// Arrange
		SecretMasker masker = Of(string.Join(configured, "first-line-of-it", "second-line"));

		// Act
		string result = masker.Mask($"a {string.Join(printed, "first-line-of-it", "second-line")} b");

		// Assert
		Assert.Equal("a *** b", result);
	}

	[Fact]
	public void Mask_IndentedLinesOfASecret_AreScrubbedWithoutTheirIndent()
	{
		// Arrange
		SecretMasker masker = Of("head-of-the-secret\n    indented-line-of-it\nshort7c");

		// Act
		string result = masker.Mask("indented-line-of-it short7c");

		// Assert: a line of fewer than eight characters is not a secret on its own.
		Assert.Equal("*** short7c", result);
	}

	#endregion

	#region The options

	/// <summary>
	/// Verifies that every secret held by the Core options is scrubbed, and that the options-only factory holds no jump-host secret.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_OfTheOptions_CoversEverySecret()
	{
		// Arrange
		NetTillerOptions options = DomainOptions("key-passphrase-1");
		SecretMasker masker = SecretMasker.ForCredentialDomain(options);

		// Act
		string result = masker.Mask($"{PASSWORD}|{ENABLE_SECRET}|key-passphrase-1|automation");

		// Assert
		Assert.Equal("***|***|***|automation", result);
	}

	/// <summary>
	/// Verifies that options without secrets yield an empty masker.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_OfTheOptions_WithoutSecrets_IsEmpty()
	{
		// Act
		SecretMasker masker = SecretMasker.ForCredentialDomain(new NetTillerOptions());

		// Assert
		Assert.True(masker.IsEmpty);
	}

	#endregion

	#region The contributors

	/// <summary>
	/// Verifies that every secret held by the Core options and every secret supplied by the contributors of the domain (a jump host, for example) is scrubbed.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_CoversEverySecret()
	{
		// Arrange
		NetTillerOptions options = DomainOptions("key-passphrase-1");
		FixedSecretsContributor contributor = new("jump-password-1", "jump-private-key-1", "jump-passphrase-1");
		SecretMasker masker = SecretMasker.ForCredentialDomain(options, [contributor]);

		// Act
		string result = masker.Mask($"{PASSWORD}|{ENABLE_SECRET}|key-passphrase-1|jump-password-1|jump-private-key-1|jump-passphrase-1|automation");

		// Assert
		Assert.Equal("***|***|***|***|***|***|automation", result);
	}

	/// <summary>
	/// Verifies that the secrets of every contributor are scrubbed, that a contributor which supplies none or only <see langword="null"/> adds nothing, and that the order of the contributors does not matter.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_WithSeveralContributors_ScrubsTheSecretsOfAllOfThem()
	{
		// Arrange
		IEnumerable<ISecretsContributor> contributors = [new FixedSecretsContributor("first-secret-1"), new FixedSecretsContributor(), new FixedSecretsContributor(null, "second-secret-2")];
		SecretMasker masker = SecretMasker.ForCredentialDomain(DomainOptions(), contributors);

		// Act
		string result = masker.Mask($"{PASSWORD}|first-secret-1|second-secret-2|automation");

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
	public void ForCredentialDomain_WithoutSecretsFromContributors_ScrubsTheCoreSecretsOnly(bool withContributor)
	{
		// Arrange
		SecretMasker masker = SecretMasker.ForCredentialDomain(DomainOptions(), withContributor ? [new FixedSecretsContributor(null, string.Empty)] : null);

		// Act
		string result = masker.Mask($"{PASSWORD}|{ENABLE_SECRET}|jump-password-1");

		// Assert
		Assert.Equal("***|***|jump-password-1", result);
	}

	/// <summary>
	/// Verifies that a multi-line secret of a contributor is taken whole: the thresholds of the constructor apply to the whole value and to each of its lines, exactly as for a private key of the options.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_WithAMultiLineSecret_ScrubsItAsAWholeAndLineByLine()
	{
		// Arrange
		const string KEY = "-----BEGIN KEY-----\nAAAAB3NzaC1yc2E-line\nshort\n-----END KEY-----";
		SecretMasker masker = SecretMasker.ForCredentialDomain(new NetTillerOptions(), [new FixedSecretsContributor(KEY)]);

		// Act
		string whole = masker.Mask($"key {KEY} end");
		string line = masker.Mask("echo AAAAB3NzaC1yc2E-line and short");

		// Assert
		Assert.Equal("key *** end", whole);
		Assert.Equal("echo *** and short", line);
	}

	/// <summary>
	/// Verifies that the contributors are asked once, when the masker is created, and not when it scrubs.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_AsksEachContributorOnce_WhenTheMaskerIsCreated()
	{
		// Arrange
		FixedSecretsContributor contributor = new("created-secret");
		SecretMasker masker = SecretMasker.ForCredentialDomain(new NetTillerOptions(), [contributor]);

		// Act
		contributor.Secrets = ["later-secret"];
		string result = masker.Mask("created-secret later-secret");

		// Assert
		Assert.Equal("*** later-secret", result);
		Assert.Equal(1, contributor.Calls);
	}

	/// <summary>
	/// Verifies that options without secrets and contributors without secrets yield an empty masker.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_WithoutSecrets_IsEmpty()
	{
		// Act
		SecretMasker masker = SecretMasker.ForCredentialDomain(new NetTillerOptions(), [new FixedSecretsContributor()]);

		// Assert
		Assert.True(masker.IsEmpty);
	}

	/// <summary>
	/// Verifies that the Core options are required.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_WithNullOptions_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => SecretMasker.ForCredentialDomain(null!, [new FixedSecretsContributor()]));
	}

	/// <summary>
	/// Verifies that an exception of a contributor reaches the caller instead of leaving the domain with a masker that lacks its secrets.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_WhenAContributorThrows_TheExceptionReachesTheCaller()
	{
		// Act and Assert
		Assert.Throws<InvalidOperationException>(() => SecretMasker.ForCredentialDomain(new NetTillerOptions(), [new ThrowingSecretsContributor()]));
	}

	#endregion

	#region Streams and the other members

	/// <summary>
	/// Verifies that a stream releases no more of a secret than masking the whole text does, wherever the text is cut into pieces.
	/// </summary>
	/// <param name="text">The whole text.</param>
	[Theory]
	[InlineData("abpass1234")]
	[InlineData("pass1234ab")]
	[InlineData("x abpass1234ab y")]
	[InlineData("==-b1b1 end")]
	[InlineData("ababpass1234")]
	[InlineData("see MIIEvQIBAD\nANBgkqhkiG\n9w0BAQEFAA\nSCBKcwggSj\nAgEAAoIBAQ\nC7 done")]
	[InlineData("k -----BEGIN KEY-----\\nMIIEvQIBADANBgkqhkiG9w0B\\nAQEFAASCBKcwggSjAgEAAoIBAQC7\\n-----END KEY----- k")]
	public void OpenStream_CutAnywhere_ReleasesNoMoreThanMask(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		SecretMasker masker = Of("ab", "pass1234", "=-", "-b1b1", KEY);
		string whole = Unmasked(masker.Mask(text));

		for (int first = 0; first <= text.Length; first++)
		{
			for (int second = first; second <= text.Length; second++)
			{
				// Act
				SecretMaskStream stream = masker.OpenStream();
				string released = stream.Push(text[..first]) + stream.Push(text[first..second]) + stream.Push(text[second..]) + stream.Complete();

				// Assert
				Assert.True(IsSubsequence(Unmasked(released), whole), $"cut at {first} and {second}: '{released}'");
			}
		}
	}

	/// <summary>
	/// Verifies that what a stream still holds at its end is replaced by the mask of this masker, and that the other members know the forms it masks.
	/// </summary>
	[Fact]
	public void Complete_And_ContainsSecret_FollowTheMasker()
	{
		// Arrange
		SecretMasker masker = Of(KEY);
		SecretMaskStream stream = masker.OpenStream();

		// Act
		string released = stream.Push("key MIIEvQIBAD\nANBg");
		string rest = stream.Complete();

		// Assert
		Assert.Equal("key ", released);
		Assert.Equal("***", rest);
		Assert.True(masker.ContainsSecret("MIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQC7"));
		Assert.False(masker.ContainsSecret("nothing of it"));
	}

	/// <summary>
	/// Verifies that the additional secret of the host is masked like the others.
	/// </summary>
	[Fact]
	public void ForCredentialDomain_WithAnAdditionalSecret_MasksIt()
	{
		// Act
		SecretMasker masker = SecretMasker.ForCredentialDomain(new NetTillerOptions(), contributors: null, additionalSecret: "key-of-the-hash");

		// Assert
		Assert.Equal("*** ok", masker.Mask("key-of-the-hash ok"));
	}

	#endregion

	private static SecretMasker Of(params string?[] secrets) => SecretMasker.ForCredentialDomain(new NetTillerOptions(), [new GivenSecrets(secrets)]);

	private static NetTillerOptions DomainOptions(string? passphrase = null) => new() { Password = PASSWORD, PrivilegedModeSecret = ENABLE_SECRET, PrivateKeyPassphrase = passphrase };

	private static string Unmasked(string masked) => masked.Replace("*", string.Empty, StringComparison.Ordinal);

	private static bool IsSubsequence(string part, string whole)
	{
		int at = 0;
		foreach (char character in part)
		{
			at = whole.IndexOf(character, at) + 1;
			if (at == 0)
			{
				return false;
			}
		}

		return true;
	}

	private sealed class GivenSecrets(string?[] secrets) : ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets() => secrets;
	}

	private sealed class FixedSecretsContributor(params IEnumerable<string?> secrets) : ISecretsContributor
	{
		public IEnumerable<string?> Secrets { get; set; } = secrets;

		public int Calls { get; private set; }

		public IEnumerable<string?> GetSecrets()
		{
			Calls++;
			return Secrets;
		}
	}

	private sealed class ThrowingSecretsContributor : ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets() => throw new InvalidOperationException("The options could not be read.");
	}
}
