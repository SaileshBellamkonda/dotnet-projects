// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PublicKeyServerTests : IDisposable
{
	private const string USER = AuthServer.USER;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly MemoryKeyStore _store = new();

	public PublicKeyServerTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(20));
		_store.With(USER, _key);
	}

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_key.Dispose();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-001")]
	public async Task SignedRequest_AuthorizedKey_SucceedsOnceAndStartsTheService()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Success(await peer.PublicKeyAsync(USER, _key, Token));

		await Replies.NothingPendingAsync(peer, Token);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-002")]
	public async Task SignedRequest_SentWithoutAQuery_Succeeds()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Success(await peer.PublicKeyAsync(USER, _key, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-003")]
	public async Task Query_AuthorizedKey_IsAnsweredWithoutAuthenticating()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		SshMessage answer = await peer.AuthenticateAsync(USER, "publickey", Requests.Query(_key), Token);

		Assert.Equal(Replies.PUBLIC_KEY_OK, answer.Number);
		SshPublicKeyFields accepted = SshAuthenticationMessages.ParsePublicKeyAccepted(answer);
		Assert.Equal(_key.Algorithm, accepted.Algorithm);
		Assert.Equal(_key.Blob, accepted.PublicKey.ToArray());
		Assert.Null(Assert.Single(host.Connections.List()).User);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-004")]
	public async Task Query_KeyThatIsNotAuthorized_Fails()
	{
		using TestKey other = TestKey.Ecdsa();
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.Query(other), Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-005")]
	public async Task QueryThenSignature_Succeeds()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		SshMessage answer = await peer.AuthenticateAsync(USER, "publickey", Requests.Query(_key), Token);
		Assert.Equal(Replies.PUBLIC_KEY_OK, answer.Number);

		Replies.Success(await peer.PublicKeyAsync(USER, _key, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-006")]
	public async Task SignedRequest_KeyThatIsNotAuthorized_Fails()
	{
		using TestKey other = TestKey.Ecdsa();
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.PublicKeyAsync(USER, other, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-007")]
	public async Task SignedRequest_WithAFlippedSignatureByte_Fails()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] signature = _key.Sign(Requests.PublicKeyData(peer.SessionId, USER, Requests.SERVICE, _key.Algorithm, _key.Blob));
		signature[^1] ^= 1;

		Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.PublicKey(_key.Algorithm, _key.Blob, signature), Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-008")]
	public async Task SignedRequest_OverAnotherSessionIdentifier_Fails()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		await using ClientPeer second = await ConnectAsync(host);

		Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.PublicKey(second.SessionId, USER, _key), Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-009")]
	public async Task SignedRequest_ReplayedOnANewConnection_Fails()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer earlier = await ConnectAsync(host);
		byte[] recorded = Requests.PublicKey(earlier.SessionId, USER, _key);
		Replies.Success(await earlier.AuthenticateAsync(USER, "publickey", recorded, Token));

		await using ClientPeer later = await ConnectAsync(host);

		Replies.Failure(await later.AuthenticateAsync(USER, "publickey", recorded, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-010")]
	public async Task SignedRequest_SignedForAnotherUserOrService_Fails()
	{
		_store.With("bob", _key);
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.PublicKey(peer.SessionId, "bob", _key), Token));
		Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.PublicKey(peer.SessionId, USER, _key, "other-service"), Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-011")]
	public async Task SignedRequest_WithAnUnsupportedAlgorithm_Fails()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] signature = _key.Sign(Requests.PublicKeyData(peer.SessionId, USER, Requests.SERVICE, "ssh-dss", _key.Blob), "ssh-dss");

		Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.PublicKey("ssh-dss", _key.Blob, signature), Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-012")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public async Task SignedRequest_WithAnotherAlgorithmThanTheHostKey_Succeeds()
	{
		using SshRsaPrivateKey hostKey = new(RSA.Create(2048));
		await using ServerHost host = await StartAsync(builder => builder.AddHostKey(ServerHost.OWNER, "rsa", hostKey));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(
			host.Listener.Connect(),
			Token,
			configure: ssh => ssh.ConfigureAlgorithms(algorithms => algorithms
				.RemovePublicKeyAlgorithm(ServerHost.OWNER, "ecdsa-sha2-nistp256")
				.RemovePublicKeyAlgorithm(ServerHost.OWNER, "rsa-sha2-256")));
		Assert.Equal("rsa-sha2-512", peer.Transport.Algorithms?.HostKey);

		Replies.Success(await peer.PublicKeyAsync(USER, _key, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-013")]
	public async Task SignedRequest_AlgorithmOfAnotherKeyType_Fails()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] signature = _key.Sign(Requests.PublicKeyData(peer.SessionId, USER, Requests.SERVICE, "rsa-sha2-256", _key.Blob), "rsa-sha2-256");

		Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.PublicKey("rsa-sha2-256", _key.Blob, signature), Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-014")]
	public async Task Query_MalformedBlob_FailsAndADeclaredLengthBeyondThePacketDisconnects()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] longField = [.. _key.Blob];
		BinaryPrimitives.WriteUInt32BigEndian(longField, int.MaxValue);
		byte[][] blobs = [_key.Blob[..^5], [.. _key.Blob, 1, 2, 3, 4], longField];

		foreach (byte[] blob in blobs)
		{
			Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.Query(_key.Algorithm, blob), Token));
		}

		byte[] beyond = new PeerDataWriter().WriteBoolean(false).WriteString(_key.Algorithm).WriteUInt32(int.MaxValue).WriteRaw([1, 2, 3]).ToArray();
		await peer.SendRequestAsync(USER, "publickey", beyond, Token);

		await AssertProtocolErrorAsync(peer);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-015")]
	public async Task SignedRequest_RsaSignatureOfAnotherName_Fails()
	{
		using TestKey rsa = TestKey.Rsa();
		_store.With(USER, rsa);
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] signature = rsa.Sign(Requests.PublicKeyData(peer.SessionId, USER, Requests.SERVICE, rsa.Algorithm, rsa.Blob), "rsa-sha2-512");

		Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.PublicKey(rsa.Algorithm, rsa.Blob, signature), Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-017")]
	public async Task SignedRequest_RsaKeyOutsideTheSizeLimits_Fails()
	{
		using TestKey small = TestKey.Rsa(1024);
		byte[] large = TestKey.RsaBlobOfSize(16392);
		_store.With(USER, small.PublicKey, TestKey.AsPublicKey(large));
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] junk = new PeerDataWriter().WriteString("rsa-sha2-256").WriteString(RandomNumberGenerator.GetBytes(2049)).ToArray();

		Replies.Failure(await peer.PublicKeyAsync(USER, small, Token));
		Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.PublicKey("rsa-sha2-256", large, junk), Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-031")]
	public async Task SignedRequest_ForAnUnknownService_Fails()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] fields = Requests.PublicKey(peer.SessionId, USER, _key, "no-such-service");

		await peer.SendRequestAsync(USER, "publickey", fields, Token, "no-such-service");

		Replies.Failure(await peer.ReceiveAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-032")]
	public async Task Requests_ForAnUnknownUser_AreAnsweredLikeAFailedOneOfAKnownUser()
	{
		using TestKey other = TestKey.Ecdsa();
		await using ServerHost host = await StartAsync();
		await using ClientPeer known = await ConnectAsync(host);
		await using ClientPeer unknown = await ConnectAsync(host);
		SshAuthenticationFailure expected = Replies.Failure(await known.PublicKeyAsync(USER, other, Token));

		SshAuthenticationFailure query = Replies.Failure(await unknown.AuthenticateAsync("mallory", "publickey", Requests.Query(_key), Token));
		SshAuthenticationFailure signed = Replies.Failure(await unknown.PublicKeyAsync("mallory", _key, Token));

		Assert.Equal(expected.Methods, query.Methods);
		Assert.Equal(expected.Methods, signed.Methods);
	}

	[Theory]
	[InlineData("user-name")]
	[InlineData("method-name")]
	[InlineData("field")]
	[InlineData("truncated")]
	[Trait("Case", "TC-AUTHPK-044")]
	public async Task Request_OversizedOrTruncated_DisconnectsBeforeAnyLookup(string broken)
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		PeerDataWriter body = new();
		byte[] bytes = broken switch
		{
			"user-name" => body.WriteUInt32(int.MaxValue).WriteRaw([1, 2, 3]).ToArray(),
			"method-name" => body.WriteString(USER).WriteString(Requests.SERVICE).WriteUInt32(int.MaxValue).ToArray(),
			"field" => body.WriteString(USER).WriteString(Requests.SERVICE).WriteString("publickey").WriteBoolean(false).WriteUInt32(int.MaxValue).ToArray(),
			_ => body.WriteString(USER).WriteString(Requests.SERVICE).ToArray(),
		};

		await peer.Transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_REQUEST, bytes), Token);

		await AssertProtocolErrorAsync(peer);
		Assert.Empty(_store.Lookups);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-045")]
	public async Task Request_UserNameThatIsNotUtf8_FailsWithoutALookup()
	{
		using RecordingLoggerFactory log = new();
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder.WithKeys(_store), log: log);
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] body = new PeerDataWriter()
			.WriteString([0x61, 0xff, 0xfe, 0x1b])
			.WriteString(Requests.SERVICE)
			.WriteString("publickey")
			.WriteRaw(Requests.Query(_key))
			.ToArray();

		await peer.Transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_REQUEST, body), Token);

		Replies.Failure(await peer.ReceiveAsync(Token));
		Assert.Empty(_store.Lookups);
		Assert.All(log.Entries, entry => Assert.DoesNotContain(entry.Message, char.IsControl));
	}

	[Theory]
	[InlineData(2047, false)]
	[InlineData(2048, true)]
	[InlineData(16384, true)]
	[InlineData(16385, false)]
	[Trait("Case", "TC-AUTHPK-048")]
	public async Task Query_AtTheRsaSizeBoundaries_IsAnsweredAccordingly(int bits, bool accepted)
	{
		byte[] blob = TestKey.RsaBlobOfSize(bits);
		_store.With(USER, TestKey.AsPublicKey(blob));
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		SshMessage answer = await peer.AuthenticateAsync(USER, "publickey", Requests.Query("rsa-sha2-256", blob), Token);

		Assert.Equal(accepted ? Replies.PUBLIC_KEY_OK : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	[Theory]
	[InlineData("refused", SshAuditOutcome.Failure)]
	[InlineData("bad signature", SshAuditOutcome.Failure)]
	[InlineData("accepted", SshAuditOutcome.Success)]
	[Trait("Case", "TC-AUTHPK-049")]
	public async Task VerifierProperties_ReachTheAuditEvent_Bounded(string attempt, SshAuditOutcome outcome)
	{
		AuditRecorder audit = new();
		Dictionary<string, string> properties = new(StringComparer.Ordinal)
		{
			["a-issuer"] = "CN=peer \u001b[31m",

			// The pair of units for the last character straddles the cut.
			["a-long"] = new string('x', 508) + "\U0001F600" + new string('y', 20),
			[new string('a', 65)] = "a name that is too long",
		};

		for (int index = 0; index < 20; index++)
		{
			properties.Add($"b-{index:D2}", "value");
		}

		await using ServerHost host = await AuthServer.StartAsync(Token, builder =>
		{
			builder.UsePublicKeyVerifier(ServerHost.OWNER, new DescribingVerifier(attempt != "refused", properties));
			builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", audit));
		});
		await using ClientPeer peer = await ConnectAsync(host);

		// A signature over another session identifier does not verify.
		if (attempt == "bad signature")
		{
			Replies.Failure(await peer.AuthenticateAsync(USER, "publickey", Requests.PublicKey(new byte[32], USER, _key), Token));
		}
		else
		{
			SshMessage answer = await peer.PublicKeyAsync(USER, _key, Token);
			Assert.Equal(attempt == "accepted" ? SshMessageNumbers.USERAUTH_SUCCESS : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
		}

		await Waiting.UntilAsync(() => audit.Authentications.Any(), Token);
		SshAuditEvent recorded = Assert.Single(audit.Authentications);
		Assert.Equal(outcome, recorded.Outcome);
		Assert.Equal(16, recorded.Properties.Count);

		// Held as received, like all text of a peer in an event: the sink that writes it escapes it.
		Assert.Equal("CN=peer \u001b[31m", recorded.Properties["a-issuer"]);
		Assert.Equal(new string('x', 508) + "...", recorded.Properties["a-long"]);
		Assert.True(recorded.Properties.ContainsKey("b-13"));
		Assert.False(recorded.Properties.ContainsKey("b-14"));
	}

	private sealed class DescribingVerifier(bool accepted, IReadOnlyDictionary<string, string> properties) : ISshPublicKeyVerifier
	{
		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification { Accepted = accepted, AuditProperties = properties });
	}

	private async Task AssertProtocolErrorAsync(ClientPeer peer)
	{
		SshDisconnectedException ended = await Replies.DisconnectedAsync(peer, Token);

		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
	}

	private Task<ServerHost> StartAsync(Action<ISshServerBuilder>? configure = null) => AuthServer.StartAsync(Token, builder =>
	{
		builder.WithKeys(_store);
		configure?.Invoke(builder);
	});

	private Task<ClientPeer> ConnectAsync(ServerHost host) => ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
}
