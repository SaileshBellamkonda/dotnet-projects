// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of how <see cref="DeviceConnectionResolver"/> decodes the secret references of the credentials it chose: every member, from each of the three sources, once for each resolution, and with a failure that quotes nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceConnectionResolverSecretTests : IDisposable
{
	private const string PASSWORD_REFERENCE = "secret:vault:pw-ref-fake";

	private const string SECRET_REFERENCE = "secret:vault:en-ref-fake";

	private const string KEY_REFERENCE = "secret:vault:key-ref-fake";

	private const string PASSPHRASE_REFERENCE = "secret:vault:pass-ref-fake";

	private const string DECODED_PASSWORD = "dec0ded-password-1";

	private const string DECODED_SECRET = "dec0ded-enable-1";

	private const string DECODED_KEY = "dec0ded-key-line-one\ndec0ded-key-line-two\n";

	private const string DECODED_PASSPHRASE = "dec0ded-passphrase-1";

	private static readonly DeviceDriverRegistry _registry = MultiProtocolLinux.Registry();

	private static readonly Dictionary<string, string> _table = new(StringComparer.Ordinal)
	{
		["pw-ref-fake"] = DECODED_PASSWORD,
		["en-ref-fake"] = DECODED_SECRET,
		["key-ref-fake"] = DECODED_KEY,
		["pass-ref-fake"] = DECODED_PASSPHRASE,
	};

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	/// <summary>The source of the credentials a test puts the references in.</summary>
	private enum Source
	{
		/// <summary>The credentials of the <see cref="DeviceTarget"/>.</summary>
		Target,

		/// <summary>The result of the credential provider.</summary>
		Provider,

		/// <summary>The options of the credential domain.</summary>
		Options,
	}

	/// <summary>What goes wrong with the decoder.</summary>
	private enum Trouble
	{
		/// <summary>Nothing serves the scheme.</summary>
		UnknownScheme,

		/// <summary>The decoder answers <see langword="null"/>.</summary>
		NoValue,

		/// <summary>The decoder throws.</summary>
		Throws,

		/// <summary>The value holds a line break.</summary>
		LineBreak,

		/// <summary>The value is longer than the limit.</summary>
		TooLong,
	}

	/// <summary>Gets every source with every trouble, by name.</summary>
	public static TheoryData<string, string> SourcesAndTroubles
	{
		get
		{
			TheoryData<string, string> rows = new();
			foreach (string source in Enum.GetNames<Source>())
			{
				foreach (string trouble in Enum.GetNames<Trouble>())
				{
					rows.Add(source, trouble);
				}
			}

			return rows;
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	private static RecordingSecretDecoder Vault() => RecordingSecretDecoder.Table("vault", _table);

	private static DeviceCredentials AllReferences() => new("netops", PASSWORD_REFERENCE, SECRET_REFERENCE, KEY_REFERENCE, PASSPHRASE_REFERENCE);

	private DeviceConnectionResolver Resolver(NetTillerOptions options, SecretDecoders? decoders, IDeviceCredentialProvider? provider = null, TransportDescriptor? transport = null) =>
		new(options, _registry, provider, _time, logger: null, outputParser: null, new NetTillerTelemetry(_meters, _time), transcriptSink: null, secretDecoders: decoders, transport: transport ?? TransportDescriptor.ForSshLike());

	private static NetTillerOptions Options(Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions options = new() { Host = "default.example.com", DeviceType = "linux", Username = "options-user", Password = "options-p4ss-fake" };
		configure?.Invoke(options);
		return options;
	}

	private static async Task<DeviceConnectionOptions> ConnectAsync(DeviceConnectionResolver resolver, DeviceTarget target) =>
		await resolver.ResolveConnectionAsync(resolver.ResolveTarget(target), target, Ct);

	private (DeviceConnectionResolver Resolver, DeviceTarget Target) Put(Source source, DeviceCredentials credentials, SecretDecoders decoders)
	{
		switch (source)
		{
			case Source.Target:
				return (Resolver(Options(), decoders), new DeviceTarget("h.example.com", Credentials: credentials));
			case Source.Provider:
				return (Resolver(Options(), decoders, new RecordingCredentialProvider(credentials)), new DeviceTarget("h.example.com"));
			default:
				return (
					Resolver(
						Options(o =>
						{
							o.Username = credentials.Username;
							o.Password = credentials.Password;
							o.PrivilegedModeSecret = credentials.PrivilegedModeSecret;
							o.PrivateKey = credentials.PrivateKey;
							o.PrivateKeyPassphrase = credentials.PrivateKeyPassphrase;
							o.PrivateKeyPath = "/keys/options-fake";
						}),
						decoders),
					new DeviceTarget("h.example.com"));
		}
	}

	#region What is decoded

	/// <summary>
	/// Verifies that a reference in any of the four members is decoded, whichever source supplied the credentials: the target, the provider or the options.
	/// </summary>
	/// <param name="sourceName">The name of the source of the credentials.</param>
	[Theory]
	[InlineData("Target")]
	[InlineData("Provider")]
	[InlineData("Options")]
	public async Task ResolveConnectionAsync_WithReferencesInEveryMember_DecodesThemWhicheverSourceSuppliedThem(string sourceName)
	{
		// Arrange
		Source source = Enum.Parse<Source>(sourceName);
		RecordingSecretDecoder vault = Vault();
		(DeviceConnectionResolver resolver, DeviceTarget target) = Put(source, AllReferences(), SecretDecoders.Create([vault]));

		// Act
		DeviceConnectionOptions connection = await ConnectAsync(resolver, target);

		// Assert
		Assert.Equal("netops", connection.Username);
		Assert.Equal(DECODED_PASSWORD, connection.Password);
		Assert.Equal(DECODED_SECRET, connection.PrivilegedModeSecret);
		Assert.Equal(DECODED_KEY, connection.PrivateKey);
		Assert.Equal(DECODED_PASSPHRASE, connection.PrivateKeyPassphrase);
		Assert.Equal(source == Source.Options ? "/keys/options-fake" : null, connection.PrivateKeyPath);
		Assert.Equal(["pw-ref-fake", "en-ref-fake", "key-ref-fake", "pass-ref-fake"], vault.References);
	}

	/// <summary>
	/// Verifies that each member is decoded on its own: the one that holds a reference is decoded, and the other three stay the literals they are.
	/// </summary>
	/// <param name="memberName">The name of the member that holds the reference.</param>
	[Theory]
	[InlineData("Password")]
	[InlineData("PrivilegedModeSecret")]
	[InlineData("PrivateKey")]
	[InlineData("PrivateKeyPassphrase")]
	public async Task ResolveConnectionAsync_WithOneReference_DecodesThatMemberAndLeavesTheLiteralsAlone(string memberName)
	{
		// Arrange
		SecretMember member = Enum.Parse<SecretMember>(memberName);
		RecordingSecretDecoder vault = Vault();
		DeviceCredentials credentials = new(
			"netops",
			member == SecretMember.Password ? PASSWORD_REFERENCE : "literal-password-fake",
			member == SecretMember.PrivilegedModeSecret ? SECRET_REFERENCE : "literal-enable-fake",
			member == SecretMember.PrivateKey ? KEY_REFERENCE : "literal-key-fake",
			member == SecretMember.PrivateKeyPassphrase ? PASSPHRASE_REFERENCE : "literal-passphrase-fake");
		DeviceConnectionResolver resolver = Resolver(Options(), SecretDecoders.Create([vault]));

		// Act
		DeviceConnectionOptions connection = await ConnectAsync(resolver, new DeviceTarget("h.example.com", Credentials: credentials));

		// Assert
		Assert.Equal(member == SecretMember.Password ? DECODED_PASSWORD : "literal-password-fake", connection.Password);
		Assert.Equal(member == SecretMember.PrivilegedModeSecret ? DECODED_SECRET : "literal-enable-fake", connection.PrivilegedModeSecret);
		Assert.Equal(member == SecretMember.PrivateKey ? DECODED_KEY : "literal-key-fake", connection.PrivateKey);
		Assert.Equal(member == SecretMember.PrivateKeyPassphrase ? DECODED_PASSPHRASE : "literal-passphrase-fake", connection.PrivateKeyPassphrase);
		_ = Assert.Single(vault.References);
	}

	/// <summary>
	/// Verifies that a literal that starts with another scheme prefix, or holds the marker elsewhere in it, reaches the connection exactly as it is, and no decoder is asked.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WithLiteralsThatLookLikeReferences_LeavesThemUntouched()
	{
		// Arrange
		RecordingSecretDecoder env = RecordingSecretDecoder.Fixed("env", DECODED_PASSWORD);
		RecordingSecretDecoder file = RecordingSecretDecoder.Fixed("file", DECODED_PASSWORD);
		RecordingSecretDecoder vault = Vault();
		DeviceCredentials credentials = new("netops", "env:NAME_FAKE_1", "file:/fake/path", "p4ss-secret:vault:pw-ref-fake", "Secret:vault:pw-ref-fake");
		DeviceConnectionResolver resolver = Resolver(Options(), SecretDecoders.Create([env, file, vault]));

		// Act
		DeviceConnectionOptions connection = await ConnectAsync(resolver, new DeviceTarget("h.example.com", Credentials: credentials));

		// Assert
		Assert.Equal("env:NAME_FAKE_1", connection.Password);
		Assert.Equal("file:/fake/path", connection.PrivilegedModeSecret);
		Assert.Equal("p4ss-secret:vault:pw-ref-fake", connection.PrivateKey);
		Assert.Equal("Secret:vault:pw-ref-fake", connection.PrivateKeyPassphrase);
		Assert.Equal(0, env.Calls + file.Calls + vault.Calls);
	}

	/// <summary>
	/// Verifies that only the credentials of the source that was chosen are decoded: a reference of a source that lost, even one nobody serves, is neither decoded nor reported.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_DecodesTheChosenSourceOnly()
	{
		// Arrange
		RecordingSecretDecoder vault = Vault();
		NetTillerOptions options = Options(o =>
		{
			o.Password = "secret:nobody:from-options-fake";
			o.PrivilegedModeSecret = "secret:nobody:from-options-fake";
		});
		RecordingCredentialProvider provider = new(new DeviceCredentials("provider-user", "provider-literal-fake"));
		DeviceConnectionResolver resolver = Resolver(options, SecretDecoders.Create([vault]), provider);

		// Act
		DeviceConnectionOptions viaTarget = await ConnectAsync(resolver, new DeviceTarget("h.example.com", Credentials: new DeviceCredentials("target-user", "target-literal-fake")));
		DeviceConnectionOptions viaProvider = await ConnectAsync(resolver, new DeviceTarget("h.example.com"));

		// Assert
		Assert.Equal("target-literal-fake", viaTarget.Password);
		Assert.Equal("provider-literal-fake", viaProvider.Password);
		Assert.Null(viaProvider.PrivilegedModeSecret);
		_ = Assert.Single(provider.Requests);
		Assert.Equal(0, vault.Calls);
	}

	/// <summary>
	/// Verifies that the user name and the key path are never decoded, even when they have the form of a reference.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_NeverDecodesTheUserNameOrTheKeyPath()
	{
		// Arrange
		RecordingSecretDecoder vault = Vault();
		DeviceConnectionResolver resolver = Resolver(Options(o =>
		{
			o.Username = "secret:vault:pw-ref-fake";
			o.PrivateKeyPath = "secret:vault:key-ref-fake";
		}), SecretDecoders.Create([vault]));

		// Act
		DeviceConnectionOptions connection = await ConnectAsync(resolver, new DeviceTarget("h.example.com"));

		// Assert
		Assert.Equal("secret:vault:pw-ref-fake", connection.Username);
		Assert.Equal("secret:vault:key-ref-fake", connection.PrivateKeyPath);
		Assert.Equal("options-p4ss-fake", connection.Password);
		Assert.Equal(0, vault.Calls);
	}

	/// <summary>
	/// Verifies that a resolution with no decoder at all treats a reference as a reference and fails, so the text of a reference is never sent to a device as a password.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WithAReferenceAndNoDecoders_FailsAndNeverUsesTheReferenceAsAPassword()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(o => o.Password = PASSWORD_REFERENCE), decoders: null);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectAsync(resolver, new DeviceTarget("h.example.com")));

		// Assert
		Assert.Equal(SecretDecoders.UnavailableMessage("vault", SecretMember.Password), failure.Message);
		Assert.DoesNotContain("pw-ref-fake", failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Order of the checks

	/// <summary>
	/// Verifies that the checks of the credentials come first and decoding after them: a call that is refused anyway (no user name for a protocol that needs one, a key for a protocol that takes a password only) asks no decoder, so a vault is not queried for nothing.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_RefusesWhatIsRefusedAnywayBeforeAskingAnyDecoder()
	{
		// Arrange
		RecordingSecretDecoder vault = Vault();
		SecretDecoders decoders = SecretDecoders.Create([vault]);
		DeviceConnectionResolver resolver = Resolver(Options(), decoders);
		DeviceConnectionResolver telnetResolver = Resolver(Options(), decoders, transport: TransportDescriptor.ForTelnetLike());
		DeviceTarget noUser = new("h.example.com", Credentials: new DeviceCredentials(Password: PASSWORD_REFERENCE));
		DeviceTarget telnetKey = new("h.example.com", DeviceType: "linux", Credentials: new DeviceCredentials("netops", PASSWORD_REFERENCE, PrivateKey: KEY_REFERENCE));
		DeviceTarget telnetNoPassword = new("h.example.com", DeviceType: "linux", Credentials: new DeviceCredentials("netops", PrivilegedModeSecret: SECRET_REFERENCE));

		// Act and Assert
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectAsync(resolver, noUser));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ConnectAsync(telnetResolver, telnetKey));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectAsync(telnetResolver, telnetNoPassword));
		Assert.Equal(0, vault.Calls);
	}

	/// <summary>
	/// Verifies that a Telnet password that is a reference is decoded like any other.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_OverTelnet_DecodesThePassword()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(), SecretDecoders.Create([Vault()]), transport: TransportDescriptor.ForTelnetLike());

		// Act
		DeviceConnectionOptions connection = await ConnectAsync(resolver, new DeviceTarget("h.example.com", DeviceType: "linux", Credentials: new DeviceCredentials(Password: PASSWORD_REFERENCE)));

		// Assert
		Assert.Equal(DECODED_PASSWORD, connection.Password);
	}

	#endregion

	#region Failures

	/// <summary>
	/// Verifies that a decoder that cannot supply a usable value fails the resolution with a credential failure whose fixed text names the scheme and the member and quotes neither the reference nor the value, whichever source held the reference.
	/// </summary>
	/// <param name="sourceName">The name of the source of the credentials.</param>
	/// <param name="troubleName">The name of what goes wrong.</param>
	[Theory]
	[MemberData(nameof(SourcesAndTroubles))]
	public async Task ResolveConnectionAsync_WhenTheValueCannotBeUsed_FailsWithFixedTextThatQuotesNothing(string sourceName, string troubleName)
	{
		// Arrange
		Source source = Enum.Parse<Source>(sourceName);
		Trouble trouble = Enum.Parse<Trouble>(troubleName);
		string leaked = "leaky-value-" + new string('z', trouble == Trouble.TooLong ? 5000 : 3);
		RecordingSecretDecoder decoder = trouble switch
		{
			Trouble.NoValue => RecordingSecretDecoder.Fixed("vault", null),
			Trouble.Throws => RecordingSecretDecoder.Failing("vault", new InvalidOperationException("vault said no for pw-ref-fake " + leaked)),
			Trouble.LineBreak => RecordingSecretDecoder.Fixed("vault", "leaky-value-one\nleaky-value-two"),
			Trouble.TooLong => RecordingSecretDecoder.Fixed("vault", leaked),
			_ => RecordingSecretDecoder.Fixed("other", leaked),
		};
		(DeviceConnectionResolver resolver, DeviceTarget target) = Put(source, new DeviceCredentials("netops", PASSWORD_REFERENCE), SecretDecoders.Create([decoder]));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectAsync(resolver, target));

		// Assert
		string expected = trouble switch
		{
			Trouble.UnknownScheme => SecretDecoders.UnavailableMessage("vault", SecretMember.Password),
			Trouble.NoValue => SecretDecoders.NoValueMessage("vault", SecretMember.Password),
			Trouble.Throws => SecretDecoders.FailedMessage("vault", SecretMember.Password),
			Trouble.LineBreak => SecretDecoders.NotAllowedMessage("vault", SecretMember.Password),
			_ => SecretDecoders.TooLongMessage("vault", SecretMember.Password),
		};
		Assert.Equal(expected, failure.Message);
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain("pw-ref-fake", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("leaky-value", failure.ToString(), StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that the failure of the first member ends the resolution: the members after it are not decoded.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WhenOneMemberFails_DoesNotDecodeTheNext()
	{
		// Arrange
		RecordingSecretDecoder vault = RecordingSecretDecoder.Table("vault", new Dictionary<string, string> { ["en-ref-fake"] = DECODED_SECRET });
		DeviceConnectionResolver resolver = Resolver(Options(), SecretDecoders.Create([vault]));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectAsync(resolver, new DeviceTarget("h.example.com", Credentials: AllReferences())));

		// Assert
		Assert.Equal(SecretDecoders.NoValueMessage("vault", SecretMember.Password), failure.Message);
		Assert.Equal(["pw-ref-fake"], vault.References);
	}

	#endregion

	#region Once for each resolution

	/// <summary>
	/// Verifies that every reference is decoded once for each resolution: a second resolution asks again (a rotated secret is picked up), and a resolution without references asks nobody.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_DecodesEachReferenceOnceForEachResolution()
	{
		// Arrange
		RecordingSecretDecoder vault = Vault();
		DeviceConnectionResolver resolver = Resolver(Options(), SecretDecoders.Create([vault]));
		DeviceTarget withReferences = new("h.example.com", Credentials: new DeviceCredentials("netops", PASSWORD_REFERENCE, SECRET_REFERENCE));
		DeviceTarget literal = new("h.example.com", Credentials: new DeviceCredentials("netops", "literal-password-fake"));

		// Act
		_ = await ConnectAsync(resolver, withReferences);
		int afterOne = vault.Calls;
		_ = await ConnectAsync(resolver, withReferences);
		int afterTwo = vault.Calls;
		_ = await ConnectAsync(resolver, literal);

		// Assert
		Assert.Equal(2, afterOne);
		Assert.Equal(4, afterTwo);
		Assert.Equal(4, vault.Calls);
	}

	/// <summary>
	/// Verifies that the token of the call reaches the decoder.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_PassesTheTokenOfTheCallToTheDecoder()
	{
		// Arrange
		RecordingSecretDecoder vault = Vault();
		DeviceConnectionResolver resolver = Resolver(Options(o => o.Password = PASSWORD_REFERENCE), SecretDecoders.Create([vault]));
		using CancellationTokenSource source = new();

		// Act
		_ = await resolver.ResolveConnectionAsync(resolver.ResolveTarget(new DeviceTarget("h.example.com")), new DeviceTarget("h.example.com"), source.Token);

		// Assert
		Assert.Equal(source.Token, Assert.Single(vault.Tokens));
	}

	#endregion

	#region Nothing printed

	/// <summary>
	/// Verifies that the options a resolution builds print nothing of the decoded values, and that the credentials that held the references print nothing either.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_PrintsNeitherTheReferencesNorTheDecodedValues()
	{
		// Arrange
		DeviceCredentials credentials = AllReferences();
		DeviceConnectionResolver resolver = Resolver(Options(), SecretDecoders.Create([Vault()]));
		DeviceTarget target = new("h.example.com", Credentials: credentials);

		// Act
		DeviceConnectionOptions connection = await ConnectAsync(resolver, target);
		string[] printed = [connection.ToString()!, credentials.ToString(), target.ToString()];

		// Assert
		Assert.All(printed, text =>
		{
			Assert.DoesNotContain("dec0ded", text, StringComparison.Ordinal);
			Assert.DoesNotContain("ref-fake", text, StringComparison.Ordinal);
		});
	}

	#endregion
}
