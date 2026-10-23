// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the public masker for connection secrets and of its stream: the same thresholds as the scrubber of a session, a secret that is split across two pieces, and the configuration rules.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretMaskingTests
{
	private const string MASK = SecretMasker.MASK;

	private const string REDACTED = ConfigRedactor.MASK;

	/// <summary>
	/// Verifies that the mask is eight asterisks, the mask of the scrubber of a session.
	/// </summary>
	[Fact]
	public void Mask_Constant_IsEightAsterisks()
	{
		// Arrange and Act
		string mask = SecretMasker.MASK;

		// Assert
		Assert.Equal("********", mask);
		Assert.Equal(SecretSet.MASK, mask);
	}

	/// <summary>
	/// Verifies that a secret of eight or more characters is masked wherever it occurs, even inside another word.
	/// </summary>
	/// <param name="secret">The secret.</param>
	[Theory]
	[InlineData("abcdefgh")]
	[InlineData("login-p4ssword")]
	[InlineData("a-much-longer-secret-value")]
	public void Mask_WithASecretOfEightOrMoreCharacters_MasksItEverywhere(string secret)
	{
		// Arrange
		SecretMasker masker = new([secret]);

		// Act
		string result = masker.Mask($"say {secret} then x{secret}y and {secret}_");

		// Assert
		Assert.Equal($"say {MASK} then x{MASK}y and {MASK}_", result);
	}

	/// <summary>
	/// Verifies that a secret of three to seven characters is masked only when it stands alone and is kept inside a longer word.
	/// </summary>
	/// <param name="secret">The secret.</param>
	[Theory]
	[InlineData("abc")]
	[InlineData("abcd")]
	[InlineData("abcde")]
	[InlineData("abcdef")]
	[InlineData("abcdefg")]
	public void Mask_WithASecretOfThreeToSevenCharacters_MasksOnlyAStandaloneToken(string secret)
	{
		// Arrange
		SecretMasker masker = new([secret]);

		// Act
		string result = masker.Mask($"{secret} table {secret}, ({secret}) {secret}z x{secret} {secret}_ {secret}");

		// Assert
		Assert.Equal($"{MASK} table {MASK}, ({MASK}) {secret}z x{secret} {secret}_ {MASK}", result);
	}

	/// <summary>
	/// Verifies that a secret of fewer than three characters is never masked, so it cannot mangle ordinary text, and that a masker that holds only such secrets is empty.
	/// </summary>
	/// <param name="secret">The secret.</param>
	[Theory]
	[InlineData("a")]
	[InlineData("ab")]
	public void Mask_WithASecretShorterThanThreeCharacters_LeavesTheTextAlone(string secret)
	{
		// Arrange
		SecretMasker masker = new([secret]);
		string text = $"{secret} {secret}{secret} x{secret} {secret}";

		// Act
		string result = masker.Mask(text);

		// Assert
		Assert.Same(text, result);
		Assert.True(masker.IsEmpty);
	}

	/// <summary>
	/// Verifies that a null or empty secret is skipped and that the others are still masked.
	/// </summary>
	[Fact]
	public void Constructor_WithNullAndEmptySecrets_SkipsThem()
	{
		// Arrange
		SecretMasker onlyBlank = new([null, string.Empty, null]);
		SecretMasker mixed = new([null, string.Empty, "login-p4ssword", null]);

		// Act
		string result = mixed.Mask("typed login-p4ssword here");

		// Assert
		Assert.True(onlyBlank.IsEmpty);
		Assert.False(mixed.IsEmpty);
		Assert.Equal($"typed {MASK} here", result);
	}

	/// <summary>
	/// Verifies that the masker is built from a copy, so a collection that changes later has no effect on it.
	/// </summary>
	[Fact]
	public void Constructor_WhenTheSourceChangesLater_DoesNotChangeTheMasker()
	{
		// Arrange
		List<string?> secrets = ["login-p4ssword"];
		SecretMasker masker = new(secrets);

		// Act
		secrets.Clear();
		secrets.Add("other-secret-1");
		string result = masker.Mask("login-p4ssword other-secret-1");

		// Assert
		Assert.Equal($"{MASK} other-secret-1", result);
	}

	/// <summary>
	/// Verifies that text without a secret comes back as the same instance and that null and empty text mask to the empty string.
	/// </summary>
	[Fact]
	public void Mask_WhenNothingIsMasked_ReturnsTheSameInstanceOrEmpty()
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword"]);
		const string clean = "nothing to hide here";

		// Act and Assert
		Assert.Same(clean, masker.Mask(clean));
		Assert.Equal(string.Empty, masker.Mask(null));
		Assert.Equal(string.Empty, masker.Mask(string.Empty));
	}

	/// <summary>
	/// Verifies that overlapping and adjacent occurrences are masked as one run and that the mask does not tell the length of the secret.
	/// </summary>
	[Fact]
	public void Mask_WithOverlappingAndAdjacentSecrets_MasksOneRunWithOneMask()
	{
		// Arrange
		SecretMasker masker = new(["hunter2-extended", "hunter2-ex", "firstsecret", "secondsecret"]);

		// Act
		string overlapping = masker.Mask("say hunter2-extended now");
		string adjacent = masker.Mask("firstsecretsecondsecret and secondsecret");

		// Assert
		Assert.Equal($"say {MASK} now", overlapping);
		Assert.Equal($"{MASK} and {MASK}", adjacent);
	}

	/// <summary>
	/// Verifies that a secret that holds a line break is found as it is and that every line of a multi-line text is masked.
	/// </summary>
	[Fact]
	public void Mask_WithMultilineText_MasksEveryLineAndASecretThatHoldsALineBreak()
	{
		// Arrange
		SecretMasker masker = new(["s3cretvalue", "first-line\nsecond-line"]);

		// Act
		string result = masker.Mask("one s3cretvalue\r\ntwo\r\ns3cretvalue start\r\nx first-line\nsecond-line y");

		// Assert
		Assert.Equal($"one {MASK}\r\ntwo\r\n{MASK} start\r\nx {MASK} y", result);
	}

	/// <summary>
	/// Verifies that the shared empty masker holds nothing and masks nothing.
	/// </summary>
	[Fact]
	public void Empty_IsShared_AndMasksNothing()
	{
		// Arrange
		const string text = "anything at all";

		// Act and Assert
		Assert.Same(SecretMasker.Empty, SecretMasker.Empty);
		Assert.True(SecretMasker.Empty.IsEmpty);
		Assert.Same(text, SecretMasker.Empty.Mask(text));
		Assert.False(SecretMasker.Empty.ContainsSecret(text));
	}

	/// <summary>
	/// Verifies that a secret of eight or more characters is contained wherever it occurs.
	/// </summary>
	[Fact]
	public void ContainsSecret_WithALongSecretInsideAWord_IsTrue()
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword"]);

		// Act and Assert
		Assert.True(masker.ContainsSecret("xlogin-p4sswordx"));
		Assert.True(masker.ContainsSecret("typed login-p4ssword"));
	}

	/// <summary>
	/// Verifies that the token rule of the mask applies: a secret of three to seven characters inside a word is not contained, and on its own it is.
	/// </summary>
	[Fact]
	public void ContainsSecret_WithAShortSecret_UsesTheTokenRule()
	{
		// Arrange
		SecretMasker masker = new(["abc"]);

		// Act and Assert
		Assert.False(masker.ContainsSecret("abcd xabc abc_ table"));
		Assert.True(masker.ContainsSecret("type abc here"));
		Assert.True(masker.ContainsSecret("(abc)"));
	}

	/// <summary>
	/// Verifies that a secret of fewer than three characters is never contained and that null, empty and clean text are not.
	/// </summary>
	[Fact]
	public void ContainsSecret_WithATooShortSecretOrNoSecretInTheText_IsFalse()
	{
		// Arrange
		SecretMasker masker = new(["ab", "login-p4ssword"]);

		// Act and Assert
		Assert.False(masker.ContainsSecret("ab ab ab"));
		Assert.False(masker.ContainsSecret(null));
		Assert.False(masker.ContainsSecret(string.Empty));
		Assert.False(masker.ContainsSecret("nothing to hide here"));
		Assert.False(SecretMasker.Empty.ContainsSecret("login-p4ssword"));
	}

	/// <summary>
	/// Verifies that a text is contained exactly when masking it changes it.
	/// </summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(AgreementTexts))]
	public void ContainsSecret_AgreesWithWhetherMaskChangesTheText(string text)
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword", "abc", "pw!", "ab"]);

		// Act
		bool contained = masker.ContainsSecret(text);
		string masked = masker.Mask(text);

		// Assert
		Assert.Equal(!string.Equals(masked, text, StringComparison.Ordinal), contained);
	}

	/// <summary>
	/// Gets the texts of the agreement test: with and without a secret, a short one inside and outside a word, and at the edges.
	/// </summary>
	public static TheoryData<string> AgreementTexts() =>
	[
		string.Empty,
		"plain text",
		"typed login-p4ssword here",
		"xlogin-p4sswordx",
		"abc",
		"abcd",
		"xabc abc_",
		"ab",
		"pw! xpw!",
		"table (abc)",
		"login-p4",
	];

	/// <summary>
	/// Verifies that a secret that is split across two pieces is held back by the first and masked whole by the second.
	/// </summary>
	[Fact]
	public void Push_WithASecretSplitAcrossTwoChunks_MasksItWhole()
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword"]);
		SecretMaskStream stream = masker.OpenStream();

		// Act
		string first = stream.Push("abc login-p4");
		bool heldAfterFirst = stream.HasHeldText;
		string second = stream.Push("ssword xyz");

		// Assert
		Assert.Equal("abc ", first);
		Assert.True(heldAfterFirst);
		Assert.Equal($"{MASK} xyz", second);
		Assert.False(stream.HasHeldText);
		Assert.Equal(string.Empty, stream.Complete());
	}

	/// <summary>
	/// Verifies that text that cannot be the beginning of a secret, a device prompt for example, is released at once and nothing is held.
	/// </summary>
	[Fact]
	public void Push_WithTextThatCannotStartASecret_ReleasesItAtOnce()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["login-p4ssword", "s3cret"]).OpenStream();

		// Act
		string prompt = stream.Push("router# ");
		string output = stream.Push("show version\nIOS 15.2\nrouter# ");

		// Assert
		Assert.Equal("router# ", prompt);
		Assert.Equal("show version\nIOS 15.2\nrouter# ", output);
		Assert.False(stream.HasHeldText);
	}

	/// <summary>
	/// Verifies that a complete short secret at the end of a piece is held until the next piece decides whether it stands alone.
	/// </summary>
	[Fact]
	public void Push_WithACompleteShortSecretAtTheEnd_HoldsItUntilTheNextChunkDecides()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["abc"]).OpenStream();

		// Act
		string first = stream.Push("the abc");
		string continued = stream.Push("d is a word");
		string alone = stream.Push("see abc");
		string ended = stream.Push(" now");

		// Assert
		Assert.Equal("the ", first);
		Assert.Equal("abcd is a word", continued);
		Assert.Equal("see ", alone);
		Assert.Equal($"{MASK} now", ended);
		Assert.False(stream.HasHeldText);
	}

	/// <summary>
	/// Verifies that an empty piece releases nothing new and keeps what is held.
	/// </summary>
	[Fact]
	public void Push_WithAnEmptyChunk_ReleasesNothingAndKeepsTheHeldText()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["login-p4ssword"]).OpenStream();
		string beforeAnythingIsHeld = stream.Push(string.Empty);
		_ = stream.Push("typed login-p4");

		// Act
		string released = stream.Push(string.Empty);

		// Assert
		Assert.Equal(string.Empty, beforeAnythingIsHeld);
		Assert.Equal(string.Empty, released);
		Assert.True(stream.HasHeldText);
	}

	/// <summary>
	/// Verifies that completing the stream masks the held ending whole, because the head of a secret must not be recorded, and that the stream starts empty again.
	/// </summary>
	[Fact]
	public void Complete_WithAHeldEnding_MasksItWholeAndStartsEmptyAgain()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["login-p4ssword"]).OpenStream();
		string released = stream.Push("see login-p4");

		// Act
		string rest = stream.Complete();
		string again = stream.Complete();

		// Assert
		Assert.Equal("see ", released);
		Assert.Equal(MASK, rest);
		Assert.False(stream.HasHeldText);
		Assert.Equal(string.Empty, again);
	}

	/// <summary>
	/// Verifies that a prompt that is itself the beginning of a secret is held (masked too much, never too little) and masked when the stream is completed.
	/// </summary>
	[Fact]
	public void Push_WithAPromptThatBeginsASecret_HoldsItUntilTheStreamIsCompleted()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["router-p4ssword"]).OpenStream();

		// Act
		string released = stream.Push("router-");
		string rest = stream.Complete();

		// Assert
		Assert.Equal(string.Empty, released);
		Assert.Equal(MASK, rest);
	}

	/// <summary>
	/// Verifies that completing a stream that holds nothing releases nothing.
	/// </summary>
	[Fact]
	public void Complete_WithNothingHeld_ReturnsEmpty()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["login-p4ssword"]).OpenStream();
		_ = stream.Push("clean text");

		// Act
		string rest = stream.Complete();

		// Assert
		Assert.Equal(string.Empty, rest);
		Assert.False(stream.HasHeldText);
	}

	/// <summary>
	/// Verifies that a stream of a masker without secrets never holds anything.
	/// </summary>
	[Fact]
	public void OpenStream_FromAnEmptyMasker_ReleasesEverythingAndHoldsNothing()
	{
		// Arrange
		SecretMaskStream stream = SecretMasker.Empty.OpenStream();

		// Act
		string released = stream.Push("anything at all");

		// Assert
		Assert.Equal("anything at all", released);
		Assert.False(stream.HasHeldText);
		Assert.Equal(string.Empty, stream.Complete());
	}

	/// <summary>
	/// Verifies that the streams of one masker do not share the held text.
	/// </summary>
	[Fact]
	public void OpenStream_Twice_GivesStreamsThatKeepSeparateState()
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword"]);
		SecretMaskStream first = masker.OpenStream();
		SecretMaskStream second = masker.OpenStream();

		// Act
		_ = first.Push("typed login-p4");
		string fromSecond = second.Push("ssword");

		// Assert
		Assert.True(first.HasHeldText);
		Assert.False(second.HasHeldText);
		Assert.Equal("ssword", fromSecond);
	}

	/// <summary>
	/// Verifies that cutting a text into two pieces anywhere gives the same text as masking it whole, once the stream is completed: no cut leaks a part of a secret and no cut changes what is masked.
	/// </summary>
	/// <param name="cut">The position of the cut.</param>
	[Theory]
	[MemberData(nameof(CutPositions))]
	public void Push_WithTheTextCutAnywhere_GivesWhatMaskGivesForTheWhole(int cut)
	{
		// Arrange
		const string Text = "user typed login-p4ssword, then s3cret and s3crets; abc table abc";
		SecretMasker masker = new(["login-p4ssword", "s3cret", "abc"]);
		SecretMaskStream stream = masker.OpenStream();

		// Act
		string first = stream.Push(Text[..cut]);
		string second = stream.Push(Text[cut..]);
		string rest = stream.Complete();

		// Assert
		Assert.Equal(masker.Mask(Text), first + second + rest);
	}

	/// <summary>
	/// Gets every position at which the text of the cut test can be cut.
	/// </summary>
	public static TheoryData<int> CutPositions() => [.. Enumerable.Range(0, 66)];

	/// <summary>
	/// Verifies that the configuration rules are applied after the literal secrets: a hash line, an SNMP community and a private key block are masked with the mask of the rules, and a literal with the mask of the masker.
	/// </summary>
	[Fact]
	public void MaskConfig_WithRuleMatchesAndALiteral_AppliesTheLiteralsAndThenTheRules()
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword"]);
		const string text = "hostname r1\nenable secret 9 $9$abc$hash\nsnmp-server community public RO\nbanner motd typed login-p4ssword here\n-----BEGIN RSA PRIVATE KEY-----\nMIIEowIBAAKCAQEA\n-----END RSA PRIVATE KEY-----\nend\n";

		// Act
		string result = masker.MaskConfig(text);

		// Assert
		Assert.Equal(
			$"hostname r1\nenable secret 9 {REDACTED}\nsnmp-server community {REDACTED} RO\nbanner motd typed {MASK} here\n-----BEGIN RSA PRIVATE KEY-----\n{REDACTED}\n-----END RSA PRIVATE KEY-----\nend\n",
			result);
	}

	/// <summary>
	/// Verifies that the literals go first: a literal on a line the rules would mask keeps the mask of the masker, because the rules leave a run of eight asterisks alone, and that masking again changes nothing.
	/// </summary>
	[Fact]
	public void MaskConfig_WithALiteralOnARuleLine_KeepsTheLiteralMaskAndIsIdempotent()
	{
		// Arrange
		SecretMasker masker = new(["hunter2-secret"]);
		const string text = "enable secret 5 hunter2-secret\nsnmp-server community public RO";

		// Act
		string once = masker.MaskConfig(text);
		string twice = masker.MaskConfig(once);

		// Assert
		Assert.Equal($"enable secret 5 {MASK}\nsnmp-server community {REDACTED} RO", once);
		Assert.Equal(once, twice);
	}

	/// <summary>
	/// Verifies that the extra line patterns are applied, with and without a secret group.
	/// </summary>
	[Fact]
	public void MaskConfig_WithExtraLinePatterns_AppliesThem()
	{
		// Arrange
		string[] patterns = [@"^\s*monitoring-token\b", @"^vendor-license\s+(?<secret>\S+)"];
		const string text = "hostname r1\n  monitoring-token abc123 extra\nvendor-license ABCD-1234 expires never\nend";

		// Act
		string result = SecretMasker.Empty.MaskConfig(text, patterns);

		// Assert
		Assert.Equal($"hostname r1\n  {REDACTED}\nvendor-license {REDACTED} expires never\nend", result);
	}

	/// <summary>
	/// Verifies that a masker without literals still applies the configuration rules, and that text the rules and the literals leave alone comes back as the same instance.
	/// </summary>
	[Fact]
	public void MaskConfig_WithAnEmptyMasker_AppliesTheRulesAndReturnsTheSameInstanceWhenNothingChanged()
	{
		// Arrange
		const string clean = "hostname r1\ninterface Gi0/1\n description uplink\nend";

		// Act
		string masked = SecretMasker.Empty.MaskConfig("snmp-server community public RO");
		string unchanged = new SecretMasker(["login-p4ssword"]).MaskConfig(clean);

		// Assert
		Assert.Equal($"snmp-server community {REDACTED} RO", masked);
		Assert.Same(clean, unchanged);
	}

	/// <summary>
	/// Verifies that an invalid extra pattern throws instead of being skipped, because skipping it would silently leak what it was meant to hide.
	/// </summary>
	[Fact]
	public void MaskConfig_WithAnInvalidPattern_Throws()
	{
		// Arrange
		string[] patterns = ["(unclosed"];

		// Act and Assert
		_ = Assert.Throws<ArgumentException>(() => SecretMasker.Empty.MaskConfig("hostname r1", patterns));
	}

	/// <summary>
	/// Verifies that the arguments are checked: a null collection of secrets, a null piece, a null configuration text.
	/// </summary>
	[Fact]
	public void Members_WithNullArguments_ThrowArgumentNullException()
	{
		// Arrange
		SecretMaskStream stream = SecretMasker.Empty.OpenStream();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => new SecretMasker(null!));
		_ = Assert.Throws<ArgumentNullException>(() => stream.Push(null!));
		_ = Assert.Throws<ArgumentNullException>(() => SecretMasker.Empty.MaskConfig(null!));
	}

	/// <summary>
	/// Verifies that one masker gives the same result to many threads at once.
	/// </summary>
	[Fact]
	public void Mask_FromManyThreads_GivesTheSameResultEveryTime()
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword", "s3cret", "abc"]);
		const string text = "user typed login-p4ssword, then s3cret and s3crets; abc table abc";
		string expected = masker.Mask(text);
		ConcurrentBag<string> results = [];

		// Act
		_ = Parallel.For(0, 2000, _ => results.Add(masker.Mask(text)));

		// Assert
		Assert.Equal(2000, results.Count);
		Assert.All(results, result => Assert.Equal(expected, result));
	}

	/// <summary>
	/// Verifies that the string form of the masker never shows a secret.
	/// </summary>
	[Fact]
	public void ToString_NeverShowsTheSecrets()
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword", "s3cretvalue", "abc"]);

		// Act
		string text = masker.ToString();

		// Assert
		Assert.DoesNotContain("login-p4ssword", text, StringComparison.Ordinal);
		Assert.DoesNotContain("s3cretvalue", text, StringComparison.Ordinal);
		Assert.DoesNotContain("abc", text, StringComparison.Ordinal);
		Assert.Equal("SecretMasker { redacted }", text);
	}
}
