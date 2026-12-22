// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostBasedServerTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string HOST = "client.example.com";
	private const string METHOD = "hostbased";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _hostKey = TestKey.Ecdsa();

	public HostBasedServerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_hostKey.Dispose();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-001")]
	public async Task Request_FromAPermittedHost_Succeeds()
	{
		HostRules rules = Permitting();
		IPEndPoint from = new(IPAddress.Parse("192.0.2.50"), 50000);
		await using ServerHost host = await StartAsync(rules);
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(from), Token);

		Replies.Success(await SendAsync(peer, USER, _hostKey, HOST, USER));

		SshHostBasedAttempt asked = Assert.Single(rules.Attempts);
		Assert.Equal((USER, HOST, USER, _hostKey.Algorithm), (asked.UserName, asked.ClientHostName, asked.ClientUserName, asked.Algorithm));
		Assert.Equal(_hostKey.Blob, asked.HostKey.Blob.ToArray());
		Assert.Equal(from, asked.RemoteEndPoint);
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-002")]
	public async Task Request_SignedWithAnUnknownKey_Fails()
	{
		using TestKey unknown = TestKey.Ecdsa();
		await using ServerHost host = await StartAsync(Permitting());
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await SendAsync(peer, USER, unknown, HOST, USER));
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-003")]
	public async Task Request_WithTheKeyOfAnotherHost_Fails()
	{
		using TestKey other = TestKey.Ecdsa();
		Dictionary<string, byte[]> known = new(StringComparer.Ordinal) { [HOST] = _hostKey.Blob, ["other.example.com"] = other.Blob };
		HostRules rules = new(attempt => known.TryGetValue(attempt.ClientHostName, out byte[]? blob) && attempt.HostKey.Blob.Span.SequenceEqual(blob));
		await using ServerHost host = await StartAsync(rules);
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await SendAsync(peer, USER, other, HOST, USER));
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-004")]
	public async Task Request_WithAFlippedSignatureByte_Fails()
	{
		await using ServerHost host = await StartAsync(Permitting());
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] signature = _hostKey.Sign(Requests.HostBasedData(peer.SessionId, USER, Requests.SERVICE, _hostKey, HOST, USER));
		signature[^1] ^= 1;

		Replies.Failure(await peer.AuthenticateAsync(USER, METHOD, Requests.HostBased(_hostKey.Algorithm, _hostKey.Blob, HOST, USER, signature), Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-005")]
	public async Task Request_SignedForAnotherSession_Fails()
	{
		await using ServerHost host = await StartAsync(Permitting());
		await using ClientPeer peer = await ConnectAsync(host);
		await using ClientPeer second = await ConnectAsync(host);

		Replies.Failure(await peer.AuthenticateAsync(USER, METHOD, Requests.HostBased(second.SessionId, USER, _hostKey, HOST, USER), Token));
	}

	[Theory]
	[InlineData("client-user")]
	[InlineData("client-host")]
	[InlineData("service")]
	[Trait("Case", "TC-AUTHHB-006")]
	public async Task Request_ChangedAfterSigning_Fails(string changed)
	{
		await using ServerHost host = await StartAsync(new HostRules(static _ => true));
		await using ClientPeer peer = await ConnectAsync(host);
		string signedService = changed == "service" ? "other-service" : Requests.SERVICE;
		byte[] signature = _hostKey.Sign(Requests.HostBasedData(peer.SessionId, USER, signedService, _hostKey, HOST, USER));
		byte[] fields = Requests.HostBased(
			_hostKey.Algorithm,
			_hostKey.Blob,
			changed == "client-host" ? "other.example.com" : HOST,
			changed == "client-user" ? "bob" : USER,
			signature);

		Replies.Failure(await peer.AuthenticateAsync(USER, METHOD, fields, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-007")]
	public async Task Request_ForAUserWithNoRuleForTheHost_Fails()
	{
		await using ServerHost host = await StartAsync(Permitting());
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await SendAsync(peer, "bob", _hostKey, HOST, "bob"));
	}

	[Theory]
	[InlineData("root", USER, false)]
	[InlineData(USER, "root", false)]
	[InlineData("root", USER, true)]
	[Trait("Case", "TC-AUTHHB-008")]
	public async Task Request_ClientUserOtherThanTheTarget_NeedsARuleForThePair(string clientUser, string user, bool mapped)
	{
		HostRules rules = new(attempt => attempt.ClientUserName == attempt.UserName
			|| (mapped && attempt.ClientUserName == clientUser && attempt.UserName == user));
		await using ServerHost host = await StartAsync(rules);
		await using ClientPeer peer = await ConnectAsync(host);

		SshMessage answer = await SendAsync(peer, user, _hostKey, HOST, clientUser);

		Assert.Equal(mapped ? SshMessageNumbers.USERAUTH_SUCCESS : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-009")]
	public async Task Request_FromAnotherAddress_WithTheAddressCheck_Fails()
	{
		SshMessage answer = await SendFromElsewhereAsync(checkAddress: true);

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-010")]
	public async Task Request_FromAnotherAddress_WithoutTheAddressCheck_Succeeds()
	{
		SshMessage answer = await SendFromElsewhereAsync(checkAddress: false);

		Replies.Success(answer);
	}

	[Theory]
	[InlineData("client.example.com.", true)]
	[InlineData("CLIENT.example.com", true)]
	[InlineData("client.example.org", false)]
	[Trait("Case", "TC-AUTHHB-011")]
	public async Task Request_HostNameForms_FollowTheMatchingOfTheRules(string name, bool accepted)
	{
		HostRules rules = new(static attempt => string.Equals(attempt.ClientHostName.TrimEnd('.'), HOST, StringComparison.OrdinalIgnoreCase));
		await using ServerHost host = await StartAsync(rules);
		await using ClientPeer peer = await ConnectAsync(host);

		SshMessage answer = await SendAsync(peer, USER, _hostKey, name, USER);

		Assert.Equal(accepted ? SshMessageNumbers.USERAUTH_SUCCESS : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-012")]
	public async Task Request_WithoutAVerifier_FailsAndTheMethodIsNotListed()
	{
		await using ServerHost host = await AuthServer.StartAsync(Token, static builder => builder.WithPasswords(new PasswordStore()));
		await using ClientPeer peer = await ConnectAsync(host);

		SshAuthenticationFailure failure = Replies.Failure(await SendAsync(peer, USER, _hostKey, HOST, USER));

		Assert.DoesNotContain(METHOD, failure.Methods);
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-013")]
	public async Task Request_WithAnUnsupportedAlgorithm_FailsWithoutVerification()
	{
		HostRules rules = Permitting();
		await using ServerHost host = await StartAsync(rules);
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] signature = _hostKey.Sign(Requests.HostBasedData(peer.SessionId, USER, Requests.SERVICE, _hostKey, HOST, USER), "ssh-dss");

		Replies.Failure(await peer.AuthenticateAsync(USER, METHOD, Requests.HostBased("ssh-dss", _hostKey.Blob, HOST, USER, signature), Token));

		Assert.Empty(rules.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-016")]
	public async Task HostBasedThenPassword_IsPartialThenSuccess()
	{
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder
			.UseHostBasedVerifier(ServerHost.OWNER, Permitting())
			.WithPasswords(new PasswordStore().With(USER, "correct-horse"))
			.Requiring(Requirements.Sequence(METHOD, "password")));
		await using ClientPeer peer = await ConnectAsync(host);

		SshAuthenticationFailure partial = Replies.Failure(await SendAsync(peer, USER, _hostKey, HOST, USER), partialSuccess: true);

		Assert.Contains("password", partial.Methods);
		Replies.Success(await peer.PasswordAsync(USER, "correct-horse", Token));
	}

	[Theory]
	[InlineData("truncated")]
	[InlineData("algorithm")]
	[InlineData("host-name")]
	[InlineData("signature")]
	[Trait("Case", "TC-AUTHHB-017")]
	public async Task Request_Malformed_DisconnectsWithoutAskingAboutTheHost(string broken)
	{
		HostRules rules = Permitting();
		await using ServerHost host = await StartAsync(rules);
		await using ClientPeer peer = await ConnectAsync(host);
		PeerDataWriter body = new();
		byte[] fields = broken switch
		{
			"algorithm" => body.WriteUInt32(int.MaxValue).ToArray(),
			"host-name" => body.WriteString(_hostKey.Algorithm).WriteString(_hostKey.Blob).WriteUInt32(int.MaxValue).ToArray(),
			"signature" => body.WriteString(_hostKey.Algorithm).WriteString(_hostKey.Blob).WriteString(HOST).WriteString(USER).WriteUInt32(int.MaxValue).ToArray(),
			_ => body.WriteString(_hostKey.Algorithm).WriteString(_hostKey.Blob).ToArray(),
		};

		await peer.SendRequestAsync(USER, METHOD, fields, Token);
		SshDisconnectedException ended = await Replies.DisconnectedAsync(peer, Token);

		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
		Assert.Empty(rules.Attempts);
	}

	// Pending: the server raises no audit events yet.
	[Fact]
	[Trait("Case", "TC-AUTHHB-018")]
	[Trait("Category", "Pending")]
	public async Task Attempts_SuccessAndFailure_AreAuditedWithTheClientHostAndUser()
	{
		AuditRecorder audit = new();
		IPEndPoint from = new(IPAddress.Parse("192.0.2.50"), 50000);
		await using ServerHost host = await StartAsync(Permitting(), builder =>
			builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", audit)));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(from), Token);

		Replies.Failure(await SendAsync(peer, "bob", _hostKey, HOST, "client-bob"));
		Replies.Success(await SendAsync(peer, USER, _hostKey, HOST, USER));
		await Waiting.UntilAsync(() => audit.Authentications.Count() >= 2, Token);

		SshAuditEvent failed = audit.Authentications.First();
		Assert.Equal((SshAuditOutcome.Failure, "bob", METHOD), (failed.Outcome, failed.UserName, failed.Method));
		Assert.Equal(from, failed.RemoteEndPoint);
		Assert.Equal(_hostKey.Fingerprint, failed.KeyFingerprint);
		Assert.Contains(HOST, failed.Properties.Values);
		Assert.Contains("client-bob", failed.Properties.Values);
		Assert.Equal(SshAuditOutcome.Success, audit.Authentications.Last().Outcome);
	}

	/// <summary>Rules that know the key of <see cref="HOST"/> and let <see cref="USER"/> in from there.</summary>
	private HostRules Permitting() => new(attempt =>
		attempt.ClientHostName == HOST
		&& attempt.HostKey.Blob.Span.SequenceEqual(_hostKey.Blob)
		&& attempt.UserName == USER
		&& attempt.ClientUserName == USER);

	// The rules stand for a host name that resolves to 192.0.2.50; the client connects from another address.
	private async Task<SshMessage> SendFromElsewhereAsync(bool checkAddress)
	{
		IPAddress resolved = IPAddress.Parse("192.0.2.50");
		HostRules rules = new(attempt => !checkAddress || (attempt.RemoteEndPoint is IPEndPoint remote && remote.Address.Equals(resolved)));
		await using ServerHost host = await StartAsync(rules);
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(new IPEndPoint(IPAddress.Parse("192.0.2.99"), 50000)), Token);

		return await SendAsync(peer, USER, _hostKey, HOST, USER);
	}

	private Task<SshMessage> SendAsync(ClientPeer peer, string user, TestKey key, string clientHost, string clientUser) =>
		peer.AuthenticateAsync(user, METHOD, Requests.HostBased(peer.SessionId, user, key, clientHost, clientUser), Token);

	private Task<ServerHost> StartAsync(HostRules rules, Action<ISshServerBuilder>? configure = null) => AuthServer.StartAsync(Token, builder =>
	{
		builder.UseHostBasedVerifier(ServerHost.OWNER, rules);
		configure?.Invoke(builder);
	});

	private Task<ClientPeer> ConnectAsync(ServerHost host) => ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
}
