// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PasswordServerTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string PASSWORD = "correct-horse";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly PasswordStore _store = new PasswordStore().With(USER, PASSWORD);

	public PasswordServerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AUTHPW-001")]
	public async Task Password_Right_Succeeds()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Success(await peer.PasswordAsync(USER, PASSWORD, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-002")]
	public async Task Password_Wrong_FailsWithoutPartialSuccess()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.PasswordAsync(USER, "wrong", Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-005")]
	public async Task Password_SentDecomposed_IsPreparedBeforeItIsChecked()
	{
		_store.With(USER, "p\u00e9ss");
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Success(await peer.PasswordAsync(USER, "pe\u0301ss", Token));
	}

	[Theory]
	[InlineData("pass\u0007word")]
	[InlineData("pass\ue000word")]
	[Trait("Case", "TC-AUTHPW-006")]
	public async Task Password_WithAProhibitedCharacter_Fails(string password)
	{
		_store.With(USER, password);
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.PasswordAsync(USER, password, Token));

		Assert.Empty(_store.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-007")]
	public async Task Password_ThatIsNotUtf8_FailsWithoutAComparison()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.AuthenticateAsync(USER, "password", Requests.Password([0x70, 0xff, 0xfe]), Token));

		Assert.Empty(_store.Attempts);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AUTHPW-008")]
	public async Task Password_Empty_IsRefusedUnlessThePolicyAllowsIt(bool allowed)
	{
		_store.With("blank", string.Empty);
		Requirements policy = new(_ => new SshAuthenticationRequirement { Sequences = [["password"]], AllowsEmptyPassword = allowed });
		await using ServerHost host = await StartAsync(builder => builder.Requiring(policy));
		await using ClientPeer blank = await ConnectAsync(host);
		await using ClientPeer set = await ConnectAsync(host);

		SshMessage answer = await blank.PasswordAsync("blank", string.Empty, Token);

		Assert.Equal(allowed ? SshMessageNumbers.USERAUTH_SUCCESS : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
		Assert.Equal(allowed, _store.Attempts.Any(static attempt => attempt.User == "blank"));
		Replies.Failure(await set.PasswordAsync(USER, string.Empty, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-009")]
	public async Task Password_UnknownUser_IsCheckedAndAnsweredLikeAWrongPassword()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer known = await ConnectAsync(host);
		await using ClientPeer unknown = await ConnectAsync(host);

		SshAuthenticationFailure wrong = Replies.Failure(await known.PasswordAsync(USER, "wrong", Token));
		SshAuthenticationFailure nobody = Replies.Failure(await unknown.PasswordAsync("mallory", "wrong", Token));

		Assert.Equal(wrong.Methods, nobody.Methods);
		Assert.Equal([USER, "mallory"], _store.Attempts.Select(static attempt => attempt.User));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-010")]
	public async Task Password_OnATransportWithoutConfidentiality_IsRefused()
	{
		await using ServerHost host = await StartAsync(builder => builder.ConfigureAlgorithms(PlainCipher.WithoutConfidentiality));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(
			host.Listener.Connect(),
			Token,
			configure: ssh => ssh.ConfigureAlgorithms(PlainCipher.WithoutConfidentiality));
		Assert.Equal(PlainCipher.NAME, peer.Transport.Algorithms?.CipherClientToServer);

		SshAuthenticationFailure failure = Replies.Failure(await peer.PasswordAsync(USER, PASSWORD, Token));

		Assert.DoesNotContain("password", failure.Methods);
		Assert.Empty(_store.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-011")]
	public async Task PasswordChange_OnATransportWithoutIntegrity_IsRefused()
	{
		await using ServerHost host = await StartAsync(builder => builder.ConfigureAlgorithms(PlainCipher.WithoutIntegrity));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(
			host.Listener.Connect(),
			Token,
			configure: ssh => ssh.ConfigureAlgorithms(PlainCipher.WithoutIntegrity));
		Assert.Equal(PlainCipher.NAME, peer.Transport.Algorithms?.MacClientToServer);

		Replies.Failure(await peer.AuthenticateAsync(USER, "password", Requests.PasswordChange(PASSWORD, "another-horse"), Token));

		Assert.Equal(PASSWORD, _store.Passwords[USER]);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-012")]
	public async Task Password_Expired_AsksForAChange()
	{
		_store.Expired[USER] = true;
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		SshMessage answer = await peer.PasswordAsync(USER, PASSWORD, Token);

		Assert.Equal(Replies.PASSWORD_CHANGE_REQUEST, answer.Number);
		Assert.NotEmpty(SshAuthenticationMessages.ParsePasswordChangeRequest(answer).Prompt);
		Assert.Null(Assert.Single(host.Connections.List()).User);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-013")]
	public async Task PasswordChange_AfterTheServerAskedForIt_Succeeds()
	{
		_store.Expired[USER] = true;
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		Assert.Equal(Replies.PASSWORD_CHANGE_REQUEST, (await peer.PasswordAsync(USER, PASSWORD, Token)).Number);

		Replies.Success(await peer.AuthenticateAsync(USER, "password", Requests.PasswordChange(PASSWORD, "another-horse"), Token));

		await using ClientPeer withNew = await ConnectAsync(host);
		await using ClientPeer withOld = await ConnectAsync(host);
		Replies.Success(await withNew.PasswordAsync(USER, "another-horse", Token));
		Replies.Failure(await withOld.PasswordAsync(USER, PASSWORD, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-014")]
	public async Task PasswordChange_NotAskedFor_Succeeds()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Success(await peer.AuthenticateAsync(USER, "password", Requests.PasswordChange(PASSWORD, "another-horse"), Token));

		Assert.Equal("another-horse", _store.Passwords[USER]);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-016")]
	public async Task PasswordChange_NotPermitted_Fails()
	{
		PasswordStore store = new PasswordStore { PermitsChanges = false }.With(USER, PASSWORD);
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder.WithPasswords(store));
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.AuthenticateAsync(USER, "password", Requests.PasswordChange(PASSWORD, "another-horse"), Token));

		Assert.Equal(PASSWORD, store.Passwords[USER]);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-017")]
	public async Task PasswordChange_ToAnUnacceptablePassword_AsksAgain()
	{
		PasswordStore store = new PasswordStore { MinimumLength = 10 }.With(USER, PASSWORD);
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder.WithPasswords(store));
		await using ClientPeer peer = await ConnectAsync(host);

		SshMessage answer = await peer.AuthenticateAsync(USER, "password", Requests.PasswordChange(PASSWORD, "short"), Token);

		Assert.Equal(Replies.PASSWORD_CHANGE_REQUEST, answer.Number);
		Assert.NotEmpty(SshAuthenticationMessages.ParsePasswordChangeRequest(answer).Prompt);
		Assert.Equal(PASSWORD, store.Passwords[USER]);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-019")]
	public async Task PasswordChange_WithAWrongOldPassword_FailsAndCounts()
	{
		_store.Expired[USER] = true;
		await using ServerHost host = await StartAsync(builder => builder.WithLimits(limits => limits.MaximumAuthenticationAttempts = 2));
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.AuthenticateAsync(USER, "password", Requests.PasswordChange("wrong", "another-horse"), Token));
		int answered = await Replies.UntilDisconnectedAsync(3, _ => peer.PasswordAsync(USER, "wrong", Token), SshMessageNumbers.USERAUTH_FAILURE);

		Assert.InRange(answered, 0, 1);
		Assert.Equal(PASSWORD, _store.Passwords[USER]);
	}

	// Pending: the server raises no audit events yet.
	[Fact]
	[Trait("Case", "TC-AUTHPW-022")]
	[Trait("Category", "Pending")]
	public async Task Passwords_ReachNoLogAuditOrTrace_AndTheirBuffersAreCleared()
	{
		const string RIGHT = "canary-right-8f2";
		const string WRONG = "canary-wrong-8f2";
		const string NEXT = "canary-next-8f2";
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		AuditRecorder audit = new();
		_store.With(USER, RIGHT);
		await using ServerHost host = await AuthServer.StartAsync(
			Token,
			builder => builder.WithPasswords(_store).ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", audit)),
			log: log);
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.PasswordAsync(USER, WRONG, Token));
		Replies.Success(await peer.AuthenticateAsync(USER, "password", Requests.PasswordChange(RIGHT, NEXT), Token));
		await Waiting.UntilAsync(() => audit.Authentications.Count() >= 2, Token);
		await Waiting.UntilAsync(() => _store.Attempts.All(static attempt => attempt.Buffer.Span.TrimStart('\0').IsEmpty), Token);

		string[] everything =
		[
			.. log.Entries.Select(entry => entry.Everything),
			.. telemetry.Activities,
			.. telemetry.Measurements,
			.. audit.Events.Select(static entry => $"{entry.Target} {entry.Action} {string.Join(' ', entry.Properties.Values)}"),
		];
		Assert.All(new[] { RIGHT, WRONG, NEXT }, secret => Assert.DoesNotContain(everything, text => text.Contains(secret, StringComparison.Ordinal)));
	}

	// Pending: the server raises no audit events yet.
	[Fact]
	[Trait("Case", "TC-AUTHPW-023")]
	[Trait("Category", "Pending")]
	public async Task PasswordAttempts_SuccessAndFailure_AreAudited()
	{
		AuditRecorder audit = new();
		IPEndPoint from = new(IPAddress.Parse("192.0.2.30"), 50000);
		await using ServerHost host = await StartAsync(builder =>
			builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", audit)));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(from), Token);

		Replies.Failure(await peer.PasswordAsync(USER, "wrong", Token));
		Replies.Success(await peer.PasswordAsync(USER, PASSWORD, Token));
		await Waiting.UntilAsync(() => audit.Authentications.Count() >= 2, Token);

		Assert.Equal([SshAuditOutcome.Failure, SshAuditOutcome.Success], audit.Authentications.Select(static entry => entry.Outcome));
		Assert.All(audit.Authentications, entry =>
		{
			Assert.Equal(USER, entry.UserName);
			Assert.Equal("password", entry.Method);
			Assert.Equal(from, entry.RemoteEndPoint);
		});
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-024")]
	public async Task Password_VeryLong_IsCheckedAndADeclaredLengthBeyondThePacketDisconnects()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		string longest = new('a', 200_000);

		Replies.Failure(await peer.PasswordAsync(USER, longest, Token));
		Assert.Equal(longest.Length, Assert.Single(_store.Attempts).Password.Length);

		byte[] beyond = new PeerDataWriter().WriteBoolean(false).WriteUInt32(int.MaxValue).WriteRaw([1, 2, 3]).ToArray();
		await peer.SendRequestAsync(USER, "password", beyond, Token);
		SshDisconnectedException ended = await Replies.DisconnectedAsync(peer, Token);

		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-025")]
	public async Task Password_WithTheMethodRemoved_FailsAndIsNotListed()
	{
		await using ServerHost host = await StartAsync(builder => builder
			.WithKeys(new MemoryKeyStore())
			.RemoveAuthenticationMethod(ServerHost.OWNER, "password"));
		await using ClientPeer peer = await ConnectAsync(host);

		SshAuthenticationFailure failure = Replies.Failure(await peer.PasswordAsync(USER, PASSWORD, Token));

		Assert.DoesNotContain("password", failure.Methods);
		Assert.Empty(_store.Attempts);
	}

	private Task<ServerHost> StartAsync(Action<ISshServerBuilder>? configure = null) => AuthServer.StartAsync(Token, builder =>
	{
		builder.WithPasswords(_store);
		configure?.Invoke(builder);
	});

	private Task<ClientPeer> ConnectAsync(ServerHost host) => ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
}
