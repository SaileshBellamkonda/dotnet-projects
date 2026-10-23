// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="SecretDecoders"/>: how the decoders of a credential domain are composed (shared and keyed, one for each scheme), and how a credential value is decoded, checked and reported when it cannot be used.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretDecodersTests
{
	private const string REFERENCE = "kv/fake/ref-0001";

	private const string VALUE = "dec0ded-fake-value-1";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string Marker(string scheme = "vault") => $"secret:{scheme}:{REFERENCE}";

	private static async Task<DeviceAuthenticationException> FailureOfAsync(SecretDecoders decoders, SecretMember member, string? value = null) =>
		await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await decoders.ResolveAsync(value ?? Marker(), member, Ct));

	private static void AssertNothingQuoted(Exception failure, params IEnumerable<string> secrets)
	{
		Assert.Null(failure.InnerException);
		foreach (string secret in secrets)
		{
			Assert.DoesNotContain(secret, failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(secret, failure.ToString(), StringComparison.Ordinal);
		}
	}

	#region Composition

	/// <summary>
	/// Verifies that decoders of different schemes live side by side, in one layer or across the shared and the keyed layer, and that nothing is reported.
	/// </summary>
	[Fact]
	public async Task Create_WithDifferentSchemes_ServesEachAndReportsNothing()
	{
		// Arrange
		RecordingSecretDecoder shared = RecordingSecretDecoder.Fixed("shared-one", "from-shared-fake");
		RecordingSecretDecoder keyed = RecordingSecretDecoder.Fixed("keyed-one", "from-keyed-fake");

		// Act
		SecretDecoders decoders = SecretDecoders.Create([shared], [keyed]);

		// Assert
		Assert.Empty(decoders.Problems);
		Assert.Equal("from-shared-fake", await decoders.ResolveAsync("secret:shared-one:x", SecretMember.Password, Ct));
		Assert.Equal("from-keyed-fake", await decoders.ResolveAsync("secret:keyed-one:x", SecretMember.Password, Ct));
	}

	/// <summary>
	/// Verifies that a decoder of the keyed layer shadows a shared decoder of the same scheme: that is the domain choosing its own vault, not a conflict.
	/// </summary>
	[Fact]
	public async Task Create_WhenTheKeyedLayerHoldsTheSchemeOfTheSharedLayer_TheKeyedDecoderWinsWithoutAProblem()
	{
		// Arrange
		RecordingSecretDecoder shared = RecordingSecretDecoder.Fixed("vault", "from-shared-fake");
		RecordingSecretDecoder keyed = RecordingSecretDecoder.Fixed("vault", "from-keyed-fake");

		// Act
		SecretDecoders decoders = SecretDecoders.Create([shared], [keyed]);

		// Assert
		Assert.Empty(decoders.Problems);
		Assert.Equal("from-keyed-fake", await decoders.ResolveAsync(Marker(), SecretMember.Password, Ct));
		Assert.Equal(0, shared.Calls);
		Assert.Equal(1, keyed.Calls);
	}

	/// <summary>
	/// Verifies that two decoders for one scheme in one layer are reported once and that the scheme then answers nothing, rather than one of the two winning silently.
	/// </summary>
	/// <param name="inKeyedLayer">Whether the two decoders are in the keyed layer.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Create_WithTwoDecodersForOneScheme_ReportsTheConflictAndAnswersNothingForIt(bool inKeyedLayer)
	{
		// Arrange
		RecordingSecretDecoder first = RecordingSecretDecoder.Fixed("vault", "from-first-fake");
		RecordingSecretDecoder second = RecordingSecretDecoder.Fixed("vault", "from-second-fake");

		// Act
		SecretDecoders decoders = inKeyedLayer ? SecretDecoders.Create([], [first, second]) : SecretDecoders.Create([first, second]);
		DeviceAuthenticationException failure = await FailureOfAsync(decoders, SecretMember.Password);

		// Assert
		Assert.Equal([SecretDecoders.ConflictMessage("vault")], decoders.Problems);
		Assert.Equal(SecretDecoders.UnavailableMessage("vault", SecretMember.Password), failure.Message);
		Assert.Equal(0, first.Calls);
		Assert.Equal(0, second.Calls);
	}

	/// <summary>
	/// Verifies that three decoders for one scheme are one problem, and that the conflict of the shared layer is still reported when the keyed layer holds a decoder of that scheme that answers.
	/// </summary>
	[Fact]
	public async Task Create_WithAConflictInTheSharedLayer_ReportsItOnceAndStillLetsTheKeyedDecoderAnswer()
	{
		// Arrange
		RecordingSecretDecoder keyed = RecordingSecretDecoder.Fixed("vault", "from-keyed-fake");

		// Act
		SecretDecoders decoders = SecretDecoders.Create(
			[RecordingSecretDecoder.Fixed("vault", "a-fake"), RecordingSecretDecoder.Fixed("vault", "b-fake"), RecordingSecretDecoder.Fixed("vault", "c-fake")],
			[keyed]);

		// Assert
		Assert.Equal([SecretDecoders.ConflictMessage("vault")], decoders.Problems);
		Assert.Equal("from-keyed-fake", await decoders.ResolveAsync(Marker(), SecretMember.Password, Ct));
	}

	/// <summary>
	/// Verifies that the same instance listed twice is one decoder: a registration repeated for the same domain is not a conflict.
	/// </summary>
	[Fact]
	public async Task Create_WithTheSameInstanceTwice_IsOneDecoder()
	{
		// Arrange
		RecordingSecretDecoder decoder = RecordingSecretDecoder.Fixed("vault", VALUE);

		// Act
		SecretDecoders decoders = SecretDecoders.Create([decoder, decoder], [decoder, decoder]);

		// Assert
		Assert.Empty(decoders.Problems);
		Assert.Equal(VALUE, await decoders.ResolveAsync(Marker(), SecretMember.Password, Ct));
	}

	/// <summary>
	/// Verifies that a decoder whose scheme breaks the grammar is reported with fixed text that does not quote the scheme, and is never used.
	/// </summary>
	/// <param name="scheme">The declared scheme.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("Vault")]
	[InlineData("va_ult")]
	[InlineData("1vault")]
	[InlineData("va:ult")]
	public async Task Create_WithASchemeThatBreaksTheGrammar_ReportsItWithoutQuotingItAndNeverUsesTheDecoder(string? scheme)
	{
		// Arrange
		RecordingSecretDecoder decoder = RecordingSecretDecoder.Fixed(scheme!, VALUE);

		// Act
		SecretDecoders decoders = SecretDecoders.Create([decoder]);

		// Assert
		string problem = Assert.Single(decoders.Problems);
		Assert.Equal(SecretDecoders.SchemeMessage(nameof(RecordingSecretDecoder)), problem);
		if (!string.IsNullOrEmpty(scheme))
		{
			Assert.DoesNotContain(scheme, problem, StringComparison.Ordinal);
		}

		_ = await FailureOfAsync(decoders, SecretMember.Password, "secret:vault:x");
		Assert.Equal(0, decoder.Calls);
	}

	/// <summary>
	/// Verifies that the problems of the shared layer and of the keyed layer are both reported, shared first.
	/// </summary>
	[Fact]
	public void Create_WithProblemsInBothLayers_ReportsBothSharedFirst()
	{
		// Arrange and Act
		SecretDecoders decoders = SecretDecoders.Create(
			[RecordingSecretDecoder.Fixed("one", "a-fake"), RecordingSecretDecoder.Fixed("one", "b-fake")],
			[RecordingSecretDecoder.Fixed("two", "c-fake"), RecordingSecretDecoder.Fixed("two", "d-fake")]);

		// Assert
		Assert.Equal([SecretDecoders.ConflictMessage("one"), SecretDecoders.ConflictMessage("two")], decoders.Problems);
	}

	/// <summary>
	/// Verifies that a set without decoders still judges the marker: a reference is never passed on as a literal, and a literal is untouched.
	/// </summary>
	[Fact]
	public async Task None_StillRefusesAReferenceAndLeavesALiteralAlone()
	{
		// Arrange
		SecretDecoders decoders = SecretDecoders.None;

		// Act
		string? literal = await decoders.ResolveAsync("p4ss-fake-literal", SecretMember.Password, Ct);
		DeviceAuthenticationException failure = await FailureOfAsync(decoders, SecretMember.PrivilegedModeSecret);

		// Assert
		Assert.Equal("p4ss-fake-literal", literal);
		Assert.Empty(decoders.Problems);
		Assert.Equal(SecretDecoders.UnavailableMessage("vault", SecretMember.PrivilegedModeSecret), failure.Message);
	}

	#endregion

	#region Resolution

	/// <summary>
	/// Verifies that a literal is returned as it is, whichever member it belongs to, and that no decoder is asked: not even a value that holds a control character or is far beyond the limits.
	/// </summary>
	/// <param name="memberName">The name of the member.</param>
	[Theory]
	[InlineData("Password")]
	[InlineData("PrivilegedModeSecret")]
	[InlineData("PrivateKey")]
	[InlineData("PrivateKeyPassphrase")]
	public async Task ResolveAsync_WithALiteral_ReturnsItUntouched(string memberName)
	{
		// Arrange
		SecretMember member = Enum.Parse<SecretMember>(memberName);
		RecordingSecretDecoder env = RecordingSecretDecoder.Fixed("env", VALUE);
		RecordingSecretDecoder file = RecordingSecretDecoder.Fixed("file", VALUE);
		SecretDecoders decoders = SecretDecoders.Create([env, file]);
		string[] literals =
		[
			" literal-p4ss-fake ",
			"env:NAME_FAKE_1",
			"file:/some/fake/path",
			"p4ss-secret:env:x",
			"secret:",
			"Secret:env:x",
			"tab\tinside\nand-line-break",
			new string('x', 70000),
		];

		// Act and Assert
		foreach (string literal in literals)
		{
			Assert.Same(literal, await decoders.ResolveAsync(literal, member, Ct));
		}

		Assert.Null(await decoders.ResolveAsync(null, member, Ct));
		Assert.Equal(string.Empty, await decoders.ResolveAsync(string.Empty, member, Ct));
		Assert.Equal(0, env.Calls + file.Calls);
	}

	/// <summary>
	/// Verifies that a reference is decoded by the decoder of its scheme, ignoring the case of the scheme, with the reference and the token of the caller, and that the value is not trimmed or changed.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithAReference_AsksTheDecoderOfTheSchemeWithTheReferenceAndTheTokenAndKeepsTheValueAsItIs()
	{
		// Arrange
		const string SPACED = "  spaced-value-fake  ";
		RecordingSecretDecoder decoder = RecordingSecretDecoder.Fixed("vault", SPACED);
		RecordingSecretDecoder other = RecordingSecretDecoder.Fixed("other", VALUE);
		SecretDecoders decoders = SecretDecoders.Create([decoder, other]);
		using CancellationTokenSource source = new();

		// Act
		string? value = await decoders.ResolveAsync("secret:VAULT:" + REFERENCE, SecretMember.Password, source.Token);

		// Assert
		Assert.Equal(SPACED, value);
		Assert.Equal([REFERENCE], decoder.References);
		Assert.Equal(source.Token, Assert.Single(decoder.Tokens));
		Assert.Equal(0, other.Calls);
	}

	/// <summary>
	/// Verifies that a reference to a scheme nobody serves fails with the fixed text that names the scheme and the member, and quotes neither the reference nor anything else.
	/// </summary>
	/// <param name="memberName">The name of the member.</param>
	[Theory]
	[InlineData("Password")]
	[InlineData("PrivilegedModeSecret")]
	[InlineData("PrivateKey")]
	[InlineData("PrivateKeyPassphrase")]
	public async Task ResolveAsync_WithAnUnknownScheme_FailsWithFixedTextThatNamesTheSchemeOnly(string memberName)
	{
		// Arrange
		SecretMember member = Enum.Parse<SecretMember>(memberName);
		SecretDecoders decoders = SecretDecoders.Create([RecordingSecretDecoder.Fixed("other", VALUE)]);

		// Act
		DeviceAuthenticationException failure = await FailureOfAsync(decoders, member, "secret:Vault:" + REFERENCE);

		// Assert
		Assert.Equal(SecretDecoders.UnavailableMessage("vault", member), failure.Message);
		Assert.Contains("'vault'", failure.Message, StringComparison.Ordinal);
		AssertNothingQuoted(failure, REFERENCE, VALUE);
	}

	/// <summary>
	/// Verifies that a decoder that has no value (null or empty) fails with fixed text, and that the failure is classified like the other credential failures of the resolution.
	/// </summary>
	/// <param name="answer">What the decoder returns.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task ResolveAsync_WhenTheDecoderHasNoValue_FailsWithFixedTextAndTheClassOfACredentialFailure(string? answer)
	{
		// Arrange
		SecretDecoders decoders = SecretDecoders.Create([RecordingSecretDecoder.Fixed("vault", answer)]);

		// Act
		DeviceAuthenticationException failure = await FailureOfAsync(decoders, SecretMember.PrivilegedModeSecret);

		// Assert
		Assert.Equal(SecretDecoders.NoValueMessage("vault", SecretMember.PrivilegedModeSecret), failure.Message);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
		AssertNothingQuoted(failure, REFERENCE);
	}

	/// <summary>
	/// Verifies that a decoder that throws, at the call or in the task it returns, fails with fixed text that holds nothing of its exception: the text and the stack of that exception can quote the reference.
	/// </summary>
	/// <param name="faultsAsynchronously">Whether the failure is the fault of the returned task.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ResolveAsync_WhenTheDecoderThrows_FailsWithFixedTextAndDoesNotKeepItsException(bool faultsAsynchronously)
	{
		// Arrange
		RecordingSecretDecoder decoder = RecordingSecretDecoder.Failing("vault", new InvalidOperationException($"the vault refused {REFERENCE} and {VALUE}"));
		decoder.FaultsAsynchronously = faultsAsynchronously;
		SecretDecoders decoders = SecretDecoders.Create([decoder]);

		// Act
		DeviceAuthenticationException failure = await FailureOfAsync(decoders, SecretMember.PrivateKeyPassphrase);

		// Assert
		Assert.Equal(SecretDecoders.FailedMessage("vault", SecretMember.PrivateKeyPassphrase), failure.Message);
		Assert.Equal(1, decoder.Calls);
		AssertNothingQuoted(failure, REFERENCE, VALUE, "the vault refused");
	}

	/// <summary>
	/// Verifies that the cancellation of the caller passes through as a cancellation, while a cancellation that the decoder raised on its own (a timeout of its own) is a failure of the decoder.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheCallerCancels_Cancels_ButACancellationOfTheDecoderItselfIsAFailure()
	{
		// Arrange
		SecretDecoders cancelled = SecretDecoders.Create([RecordingSecretDecoder.Failing("vault", new OperationCanceledException())]);
		SecretDecoders timedOut = SecretDecoders.Create([RecordingSecretDecoder.Failing("vault", new OperationCanceledException())]);
		using CancellationTokenSource source = new();
		await source.CancelAsync();

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await cancelled.ResolveAsync(Marker(), SecretMember.Password, source.Token));
		DeviceAuthenticationException failure = await FailureOfAsync(timedOut, SecretMember.Password);
		Assert.Equal(SecretDecoders.FailedMessage("vault", SecretMember.Password), failure.Message);
	}

	/// <summary>
	/// Verifies that a value of the password kinds holds no control character and no line break: the failure is the fixed text, and neither the value nor the reference is quoted.
	/// </summary>
	/// <param name="memberName">The name of the member.</param>
	/// <param name="forbidden">A character the value holds.</param>
	[Theory]
	[InlineData("Password", '\n')]
	[InlineData("Password", '\r')]
	[InlineData("Password", '\t')]
	[InlineData("Password", '\0')]
	[InlineData("Password", '\u007f')]
	[InlineData("Password", '\u0085')]
	[InlineData("Password", (char)0x2028)]
	[InlineData("Password", (char)0x2029)]
	[InlineData("PrivilegedModeSecret", '\n')]
	[InlineData("PrivilegedModeSecret", '\u001b')]
	[InlineData("PrivateKeyPassphrase", '\r')]
	[InlineData("PrivateKeyPassphrase", '\t')]
	[InlineData("PrivateKey", '\t')]
	[InlineData("PrivateKey", '\0')]
	[InlineData("PrivateKey", '\u001b')]
	[InlineData("PrivateKey", '\u007f')]
	[InlineData("PrivateKey", '\u0085')]
	[InlineData("PrivateKey", (char)0x2028)]
	[InlineData("PrivateKey", (char)0x2029)]
	public async Task ResolveAsync_WhenTheValueHoldsACharacterThatIsNotAllowed_FailsWithFixedText(string memberName, char forbidden)
	{
		// Arrange
		SecretMember member = Enum.Parse<SecretMember>(memberName);
		string decoded = $"first-part-fake{forbidden}second-part-fake";
		SecretDecoders decoders = SecretDecoders.Create([RecordingSecretDecoder.Fixed("vault", decoded)]);

		// Act
		DeviceAuthenticationException failure = await FailureOfAsync(decoders, member);

		// Assert
		Assert.Equal(SecretDecoders.NotAllowedMessage("vault", member), failure.Message);
		AssertNothingQuoted(failure, REFERENCE, "first-part-fake", "second-part-fake");
	}

	/// <summary>
	/// Verifies that a private key, which is text of several lines, may hold line breaks (and nothing else of the control characters) and that the key is returned with its line breaks as the decoder gave it.
	/// </summary>
	/// <param name="lineBreak">The line break.</param>
	[Theory]
	[InlineData("\n")]
	[InlineData("\r\n")]
	public async Task ResolveAsync_ForAPrivateKey_AllowsLineBreaksAndKeepsThemAsTheyAre(string lineBreak)
	{
		// Arrange
		string key = string.Join(lineBreak, "key-header-fake", "key-body-line-one-fake", "key-body-line-two-fake", "key-footer-fake") + lineBreak;
		SecretDecoders decoders = SecretDecoders.Create([RecordingSecretDecoder.Fixed("vault", key)]);

		// Act
		string? value = await decoders.ResolveAsync(Marker(), SecretMember.PrivateKey, Ct);

		// Assert
		Assert.Equal(key, value);
	}

	/// <summary>
	/// Verifies that the length limit is inclusive for each kind (4096 characters for the passwords and the passphrase, 65536 for a private key) and that one character more is refused with fixed text.
	/// </summary>
	/// <param name="memberName">The name of the member.</param>
	/// <param name="limit">The longest value allowed for it.</param>
	[Theory]
	[InlineData("Password", 4096)]
	[InlineData("PrivilegedModeSecret", 4096)]
	[InlineData("PrivateKeyPassphrase", 4096)]
	[InlineData("PrivateKey", 65536)]
	public async Task ResolveAsync_BoundsTheLengthOfTheValue(string memberName, int limit)
	{
		// Arrange
		SecretMember member = Enum.Parse<SecretMember>(memberName);
		string atLimit = new('x', limit);
		string overLimit = new('x', limit + 1);
		SecretDecoders accepting = SecretDecoders.Create([RecordingSecretDecoder.Fixed("vault", atLimit)]);
		SecretDecoders refusing = SecretDecoders.Create([RecordingSecretDecoder.Fixed("vault", overLimit)]);

		// Act
		string? accepted = await accepting.ResolveAsync(Marker(), member, Ct);
		DeviceAuthenticationException failure = await FailureOfAsync(refusing, member);

		// Assert
		Assert.Equal(limit, accepted!.Length);
		Assert.Equal(SecretDecoders.TooLongMessage("vault", member), failure.Message);
		Assert.Equal(limit, SecretDecoders.MaxLengthOf(member));
		AssertNothingQuoted(failure, REFERENCE, overLimit);
	}

	/// <summary>
	/// Verifies that a value that is both too long and holds a forbidden character is refused (the fixed text is the one of the length, which is judged first and so never scans a huge value).
	/// </summary>
	[Fact]
	public async Task ResolveAsync_JudgesTheLengthBeforeTheCharacters()
	{
		// Arrange
		SecretDecoders decoders = SecretDecoders.Create([RecordingSecretDecoder.Fixed("vault", new string('x', 4096) + "\n")]);

		// Act
		DeviceAuthenticationException failure = await FailureOfAsync(decoders, SecretMember.Password);

		// Assert
		Assert.Equal(SecretDecoders.TooLongMessage("vault", SecretMember.Password), failure.Message);
	}

	/// <summary>
	/// Verifies that the fixed texts name the member by its name in <see cref="DeviceCredentials"/> and the scheme, and nothing that varies.
	/// </summary>
	[Fact]
	public void Messages_NameTheSchemeAndTheMemberOnly()
	{
		// Arrange
		(SecretMember Member, string Name)[] members =
		[
			(SecretMember.Password, nameof(DeviceCredentials.Password)),
			(SecretMember.PrivilegedModeSecret, nameof(DeviceCredentials.PrivilegedModeSecret)),
			(SecretMember.PrivateKey, nameof(DeviceCredentials.PrivateKey)),
			(SecretMember.PrivateKeyPassphrase, nameof(DeviceCredentials.PrivateKeyPassphrase)),
		];

		// Act and Assert
		foreach ((SecretMember member, string name) in members)
		{
			string[] texts =
			[
				SecretDecoders.UnavailableMessage("vault", member),
				SecretDecoders.NoValueMessage("vault", member),
				SecretDecoders.FailedMessage("vault", member),
				SecretDecoders.TooLongMessage("vault", member),
				SecretDecoders.NotAllowedMessage("vault", member),
			];
			Assert.Equal(texts.Length, texts.Distinct(StringComparer.Ordinal).Count());
			Assert.All(texts, text =>
			{
				Assert.Contains("'vault'", text, StringComparison.Ordinal);
				Assert.Contains(name, text, StringComparison.Ordinal);
			});
		}
	}

	#endregion
}
