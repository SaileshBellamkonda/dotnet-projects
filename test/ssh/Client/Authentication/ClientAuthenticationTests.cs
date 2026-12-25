// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The client's run of its methods (RFC 4252 sections 4 to 6), on the authentication alone: the order of the methods,
/// partial success, banners, and what a server can do wrong before it lets the client in.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClientAuthenticationTests : IDisposable
{
	private const int MAXIMUM_LENGTH = 4096;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly BannerHandlerDouble _banners = new();

	public ClientAuthenticationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-037")]
	public async Task Methods_RunInTheCallersOrder_AndUnlistedOnesAreSkipped()
	{
		PromptHandlerDouble handler = new();
		await using ScriptedAuthentication session = await StartAsync(
			request => request is { MethodName: "publickey" }
				? AcceptKey(request, SshAuthenticationMessages.Success())
				: [Failure("publickey", "password")],
			Settings(
				new PasswordMethod("wrong-password"),
				new SshKeyboardInteractiveAuthenticationMethod(handler),
				new SshPublicKeyAuthenticationMethod(new SignerDouble())));

		await session.Login.WaitAsync(Token);

		Assert.Equal(["none", "password", "publickey", "publickey"], session.Requests);
		Assert.Empty(handler.Requests);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-036")]
	public async Task PartialSuccess_GoesOnWithTheNewList()
	{
		await using ScriptedAuthentication session = await StartAsync(
			request => request?.MethodName switch
			{
				"publickey" => AcceptKey(request, Failure(partialSuccess: true, "password")),
				"password" => [SshAuthenticationMessages.Success()],
				_ => [Failure("publickey")],
			},
			Settings(new SshPublicKeyAuthenticationMethod(new SignerDouble()), new PasswordMethod(TestServer.PASSWORD)));

		await session.Login.WaitAsync(Token);

		Assert.Equal(["none", "publickey", "publickey", "password"], session.Requests);
	}

	// Two keys are required: the method runs again after the partial success and reaches its second key.
	[Fact]
	[Trait("Case", "TC-AUTHPK-020")]
	public async Task TheSameMethod_RunsAgainAfterItsPartialSuccess()
	{
		int accepted = 0;
		byte[]? used = null;
		await using ScriptedAuthentication session = await StartAsync(
			request =>
			{
				if (request is not { MethodName: "publickey" })
				{
					return [Failure("publickey")];
				}

				(bool isSigned, string algorithm, byte[] key, byte[] _) = AuthenticationWire.PublicKey(request.MethodFields);

				if (used is not null && used.AsSpan().SequenceEqual(key))
				{
					return [Failure("publickey")];
				}

				if (!isSigned)
				{
					return [SshAuthenticationMessages.PublicKeyAccepted(algorithm, key)];
				}

				used = key;

				return [++accepted == 2 ? SshAuthenticationMessages.Success() : Failure(partialSuccess: true, "publickey")];
			},
			Settings(new SshPublicKeyAuthenticationMethod(new SignerDouble(), new SignerDouble())));

		await session.Login.WaitAsync(Token);

		Assert.Equal(2, accepted);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-038")]
	public async Task EveryMethodFailing_ReportsWhatIsLeft_AndThatOneHadSucceeded()
	{
		await using ScriptedAuthentication session = await StartAsync(
			request => request?.MethodName switch
			{
				"publickey" => AcceptKey(request, Failure(partialSuccess: true, "password")),
				"password" => [Failure("password")],
				_ => [Failure("publickey")],
			},
			Settings(new SshPublicKeyAuthenticationMethod(new SignerDouble()), new PasswordMethod("wrong-password")));

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => session.Login.WaitAsync(Token));

		Assert.Equal(["password"], failure.RemainingMethods);
		Assert.True(failure.PartialSuccess);
		SshDisconnectedException ended = await session.Ended.Task.WaitAsync(Token);
		Assert.Equal(SshDisconnectReason.NoMoreAuthMethodsAvailable, ended.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-026")]
	public async Task ServerThatOffersOnlyAMethodTheCallerLacks_IsReported()
	{
		await using ScriptedAuthentication session = await StartAsync(
			static _ => [Failure("keyboard-interactive")],
			Settings(new PasswordMethod(TestServer.PASSWORD)));

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => session.Login.WaitAsync(Token));

		Assert.Equal(["keyboard-interactive"], failure.RemainingMethods);
		Assert.False(failure.PartialSuccess);
		Assert.Equal(["none"], session.Requests);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-037")]
	public async Task MethodsThatTheCallerDoesNotAllow_AreNotSent()
	{
		SshClientAuthenticationSettings settings = Settings(
			new PasswordMethod(TestServer.PASSWORD), new SshPublicKeyAuthenticationMethod(new SignerDouble()));
		settings.Options.AllowedMethods.Add("publickey");
		await using ScriptedAuthentication session = await StartAsync(static _ => [Failure("publickey", "password")], settings);

		await Assert.ThrowsAsync<SshAuthenticationException>(() => session.Login.WaitAsync(Token));

		Assert.DoesNotContain("password", session.Requests);
		Assert.Contains("publickey", session.Requests);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-010")]
	public async Task MethodThatNeedsMoreProtection_IsNotRun()
	{
		// This method does not check the transport itself, so only the run can keep its password back.
		await using ScriptedAuthentication session = await StartAsync(
			static _ => [Failure("password")],
			Settings(new PasswordMethod(TestServer.PASSWORD)),
			PlainAlgorithms);

		await Assert.ThrowsAsync<SshAuthenticationException>(() => session.Login.WaitAsync(Token));

		Assert.Equal(["none"], session.Requests);
	}

	// A method that gives up, by its exception or without sending anything, leaves the next one to try.
	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-005")]
	[Trait("Case", "TC-AUTHCLIENT-013")]
	public async Task MethodThatGivesUp_LeavesTheNextOne()
	{
		SignerDouble signer = new() { Failure = new SshKeyException("The signer failed.") };
		await using ScriptedAuthentication session = await StartAsync(
			request => request?.MethodName switch
			{
				"publickey" => AcceptKey(request, SshAuthenticationMessages.Success()),
				"password" => [SshAuthenticationMessages.Success()],
				_ => [Failure("publickey", "password")],
			},
			Settings(new SshPublicKeyAuthenticationMethod(signer), new PasswordMethod(TestServer.PASSWORD)));

		await session.Login.WaitAsync(Token);

		Assert.Equal(["none", "publickey", "password"], session.Requests);
	}

	// The reply to a request its method did not read is still that request's: here the success ends the run.
	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-006")]
	public async Task ReplyThatAMethodDidNotRead_IsStillTaken()
	{
		Scripted unread = new("publickey", static async (context, cancellationToken) =>
		{
			await context.SendRequestAsync(ReadOnlyMemory<byte>.Empty, cancellationToken);
			await Assert.ThrowsAsync<InvalidOperationException>(
				() => context.SendRequestAsync(ReadOnlyMemory<byte>.Empty, cancellationToken).AsTask());

			throw new SshAuthenticationException("Gave up.");
		});
		await using ScriptedAuthentication session = await StartAsync(
			static request => request is { MethodName: "publickey" } ? [SshAuthenticationMessages.Success()] : [Failure("publickey")],
			Settings(unread));

		await session.Login.WaitAsync(Token);

		Assert.Equal(["none", "publickey"], session.Requests);
	}

	// Each request takes the messages of its method as often as the method declares, not each run.
	[Theory]
	[InlineData(60, 2)]
	[InlineData(61, 1)]
	[InlineData(80, 1)]
	[Trait("Case", "TC-AUTHCLIENT-007")]
	public async Task MessageThatDoesNotBelong_EndsTheConnection_EvenWhereTheMethodIgnoresIt(byte number, int times)
	{
		Scripted swallowing = new("publickey", static async (context, cancellationToken) =>
		{
			await context.SendRequestAsync(ReadOnlyMemory<byte>.Empty, cancellationToken);

			try
			{
				while ((await context.ReceiveAsync(cancellationToken)).Status == SshAuthenticationStatus.MethodMessage)
				{
				}
			}
			catch (SshException)
			{
				// The method makes nothing of it.
			}
		});
		await using ScriptedAuthentication session = await StartAsync(
			request => request is { MethodName: "publickey" }
				? [.. Enumerable.Repeat(new SshMessage(number, new byte[4]), times), SshAuthenticationMessages.Success()]
				: [Failure("publickey")],
			Settings(swallowing));

		SshException failure = await Assert.ThrowsAnyAsync<SshException>(() => session.Login.WaitAsync(Token));

		Assert.Equal(SshDisconnectReason.ProtocolError, failure.DisconnectReason);
		SshDisconnectedException ended = await session.Ended.Task.WaitAsync(Token);
		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
	}

	// A server that answers every method with a partial success would otherwise be asked for ever.
	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-038")]
	public async Task EndlessPartialSuccess_IsGivenUpOn()
	{
		await using ScriptedAuthentication session = await StartAsync(
			static request => [Failure(partialSuccess: request is { MethodName: "password" }, "password")],
			Settings(new PasswordMethod(TestServer.PASSWORD)));

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => session.Login.WaitAsync(Token));

		Assert.True(failure.PartialSuccess);
		Assert.InRange(session.Requests.Count, 3, 40);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AUTHCLIENT-034")]
	public async Task Banner_IsDelivered_UnlessTurnedOff(bool deliver)
	{
		SshClientAuthenticationSettings settings = Settings();
		settings.Options.DeliverBanners = deliver;
		await using ScriptedAuthentication session = await StartAsync(
			static _ => [SshAuthenticationMessages.Banner("Authorized use only."), SshAuthenticationMessages.Success()], settings);

		await session.Login.WaitAsync(Token);

		Assert.Equal(deliver ? ["Authorized use only."] : [], _banners.Banners.Select(static banner => banner.Message));
		Assert.All(_banners.Banners, static banner => Assert.Equal((TestServer.HOST, 2222), (banner.HostName, banner.Port)));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-035")]
	public async Task BannerWithControlCharacters_ArrivesEscaped_WithItsLines()
	{
		await using ScriptedAuthentication session = await StartAsync(
			static _ => [SshAuthenticationMessages.Banner("\u001b[2Jfirst\r\nsecond\u0007", "\u001ben"), SshAuthenticationMessages.Success()],
			Settings());

		await session.Login.WaitAsync(Token);

		SshBanner banner = Assert.Single(_banners.Banners);
		Assert.DoesNotContain('\u001b', banner.Message);
		Assert.DoesNotContain('\u0007', banner.Message);
		Assert.DoesNotContain('\u001b', banner.LanguageTag);
		Assert.Equal(2, banner.Message.ReplaceLineEndings("\n").Split('\n').Length);
	}

	// Banners that are turned off still count: the limits are on what the server may send.
	[Theory]
	[InlineData(1, MAXIMUM_LENGTH + 1, true)]
	[InlineData(11, 16, true)]
	[InlineData(11, 16, false)]
	[Trait("Case", "TC-AUTHCLIENT-035")]
	public async Task BannersBeyondTheLimits_EndTheConnection(int count, int length, bool deliver)
	{
		SshClientAuthenticationSettings settings = Settings();
		settings.Options.DeliverBanners = deliver;
		settings.Options.MaximumBannerLength = MAXIMUM_LENGTH;
		await using ScriptedAuthentication session = await StartAsync(
			_ => [.. Enumerable.Repeat(SshAuthenticationMessages.Banner(new string('a', length)), count), SshAuthenticationMessages.Success()],
			settings);

		SshException failure = await Assert.ThrowsAnyAsync<SshException>(() => session.Login.WaitAsync(Token));

		Assert.Equal(SshDisconnectReason.ProtocolError, failure.DisconnectReason);
		Assert.True(_banners.Banners.Count <= 10);
		Assert.All(_banners.Banners, static banner => Assert.True(banner.Message.Length <= MAXIMUM_LENGTH));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-015")]
	public async Task FailureAfterAPasswordChange_HoldsNeitherPassword()
	{
		const string PASSWORD = "wrong-secret-1";
		const string NEW_PASSWORD = "new-secret-2";
		PasswordProviderDouble provider = new(PASSWORD, NEW_PASSWORD);
		int requests = 0;
		await using ScriptedAuthentication session = await StartAsync(
			request => request is { MethodName: "password" } && requests++ == 0
				? [SshAuthenticationMessages.PasswordChangeRequest("Your password has expired.")]
				: [Failure("password")],
			Settings(new SshPasswordAuthenticationMethod(provider)));

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => session.Login.WaitAsync(Token));

		Assert.DoesNotContain(PASSWORD, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(NEW_PASSWORD, failure.ToString(), StringComparison.Ordinal);
		Assert.Equal(["none", "password", "password"], session.Requests);
		Assert.True(provider.AllOverwritten);
	}

	private static SshMessage Failure(params string[] methods) => SshAuthenticationMessages.Failure(methods, partialSuccess: false);

	private static SshMessage Failure(bool partialSuccess, params string[] methods) => SshAuthenticationMessages.Failure(methods, partialSuccess);

	private static IReadOnlyList<SshMessage> AcceptKey(SshAuthenticationRequest request, SshMessage result)
	{
		(bool isSigned, string algorithm, byte[] key, byte[] _) = AuthenticationWire.PublicKey(request.MethodFields);

		return isSigned ? [result] : [SshAuthenticationMessages.PublicKeyAccepted(algorithm, key)];
	}

	// The cipher none, put first: nothing is encrypted.
	private static void PlainAlgorithms(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddCipher(TestClient.OWNER, new PlainCipher("none"))
		.UpdateAlgorithmOrder(TestClient.OWNER, SshAlgorithmCategory.Cipher, static names => [.. names.OrderByDescending(static name => name == "none")]);

	private SshClientAuthenticationSettings Settings(params ISshClientAuthenticationMethod[] methods) => new()
	{
		HostName = TestServer.HOST,
		Port = 2222,
		UserName = TestServer.USER,
		Methods = methods,
		BannerHandler = _banners,
	};

	private Task<ScriptedAuthentication> StartAsync(
		Func<SshAuthenticationRequest?, IReadOnlyList<SshMessage>> answer,
		SshClientAuthenticationSettings settings,
		Action<ISshAlgorithmsBuilder>? algorithms = null) => ScriptedAuthentication.StartAsync(answer, settings, Token, algorithms);

	[Fact]
	[Trait("Case", "TC-LEGACY-007")]
	public async Task Method_IsToldTheRegisteredPublicKeyAlgorithms()
	{
		IReadOnlyList<string> told = [];
		await using ScriptedAuthentication session = await StartAsync(
			static request => [request?.MethodName == "first" ? SshAuthenticationMessages.Success() : SshAuthenticationMessages.Failure(["first"], partialSuccess: false)],
			Settings(new Scripted("first", async (context, token) =>
			{
				told = context.PublicKeyAlgorithms;
				await context.SendRequestAsync(default, token);
				await context.ReceiveAsync(token);
			})));

		await session.Login.WaitAsync(Token);

		// The library registers no SHA-1 signature.
		Assert.Contains("rsa-sha2-512", told);
		Assert.DoesNotContain("ssh-rsa", told);
	}

	// Under a restriction that forbids "none", the client starts with its first method it allows.
	[Fact]
	[Trait("Case", "TC-CNSA-005")]
	public async Task Restriction_SendsNoNoneRequest_AndRunsOnlyTheMethodsItAllows()
	{
		List<string> ran = [];
		Scripted Method(string name) => new(name, async (context, token) =>
		{
			ran.Add(name);
			await context.SendRequestAsync(default, token);
			await context.ReceiveAsync(token);
		});
		List<string> asked = [];
		await using ScriptedAuthentication session = await StartAsync(
			request =>
			{
				asked.Add(request?.MethodName ?? string.Empty);

				return [SshAuthenticationMessages.Success()];
			},
			Settings(Method("first"), Method("second")),
			static scope => scope.AddRestriction("test", new OnlySecond()));

		await session.Login.WaitAsync(Token);

		Assert.Equal(["second"], ran);
		Assert.Equal(["second"], asked);
	}

	[Fact]
	[Trait("Case", "TC-CNSA-002")]
	public async Task Restriction_SaysWhichKeysTheClientMaySignWith()
	{
		using ISshPrivateKey key = new SshRsaKeyType().Generate(2048);
		bool[] allowed = [];
		await using ScriptedAuthentication session = await StartAsync(
			static _ => [SshAuthenticationMessages.Success()],
			Settings(new Scripted("second", async (context, token) =>
			{
				allowed = [context.AllowsKey("rsa-sha2-256", key.PublicKey.Blob), context.AllowsKey("ssh-rsa", key.PublicKey.Blob)];
				await context.SendRequestAsync(default, token);
				await context.ReceiveAsync(token);
			})),
			static scope => scope.AddRestriction("test", new OnlySecond()));

		await session.Login.WaitAsync(Token);

		// The library registers no SHA-1 signature.
		Assert.Equal([true, false], allowed);
	}

	private sealed class OnlySecond : ISshRestriction
	{
		public string Name => "second";

		public bool AllowsAuthenticationMethod(string name) => name == "second";
	}

	private sealed class Scripted(
		string name,
		Func<ISshClientAuthenticationContext, CancellationToken, ValueTask> run) : ISshClientAuthenticationMethod
	{
		public string Name => name;

		public SshTransportProtections RequiredProtection => SshTransportProtections.None;

		public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [new SshMessageDeclaration(60, SentByServer: true, MaximumCount: 1)];

		public ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default) =>
			run(context, cancellationToken);
	}
}
