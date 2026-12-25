// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The <c>hostbased</c> method of the server (RFC 4252 section 9).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostBasedMethodTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string HOST = "client.example.com";
	private const string METHOD = "hostbased";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _hostKey = TestKey.Ecdsa();

	public HostBasedMethodTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_hostKey.Dispose();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-001")]
	public async Task SignedRequest_OfAnAdmittedHost_Authenticates()
	{
		HostRules rules = new(static _ => true);
		await using AuthenticationSession session = await StartAsync(rules);

		Replies.Success(await SendAsync(session, USER, "operator"));

		SshAuthenticatedUser user = await session.Login;
		Assert.Equal([METHOD], user.Methods);
		Assert.Equal([_hostKey.Fingerprint], user.KeyFingerprints);
		SshHostBasedAttempt asked = Assert.Single(rules.Attempts);
		Assert.Equal((USER, HOST, "operator", _hostKey.Algorithm), (asked.UserName, asked.ClientHostName, asked.ClientUserName, asked.Algorithm));
		Assert.Equal(_hostKey.Blob, asked.HostKey.Blob.ToArray());
		Assert.Equal(AuthenticationSession.Source, asked.RemoteEndPoint);
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-007")]
	public async Task HostOrUserThatTheRulesRefuse_Fails()
	{
		await using AuthenticationSession session = await StartAsync(new HostRules(static attempt => attempt.ClientUserName == attempt.UserName));

		Replies.Failure(await SendAsync(session, USER, "root"));
		Replies.Success(await SendAsync(session, USER, USER));
	}

	// The verifier hears only of requests that prove the host key.
	[Theory]
	[InlineData("flipped signature")]
	[InlineData("other session")]
	[InlineData("client user changed")]
	[InlineData("client host changed")]
	[InlineData("other service")]
	[InlineData("unsupported algorithm")]
	[InlineData("algorithm of another key type")]
	[InlineData("truncated blob")]
	[Trait("Case", "TC-AUTHHB-004")]
	[Trait("Case", "TC-AUTHHB-005")]
	[Trait("Case", "TC-AUTHHB-006")]
	[Trait("Case", "TC-AUTHHB-013")]
	public async Task RequestThatDoesNotProveTheHostKey_Fails_WithoutAskingTheVerifier(string broken)
	{
		HostRules rules = new(static _ => true);
		await using AuthenticationSession session = await StartAsync(rules);
		ReadOnlyMemory<byte> sessionId = session.Client.SessionId;
		byte[] signature = Sign(sessionId, broken == "other service" ? "other-service" : Requests.SERVICE, _hostKey.Algorithm);
		byte[] fields = broken switch
		{
			"flipped signature" => Fields(_hostKey.Algorithm, _hostKey.Blob, [.. signature[..^1], (byte)(signature[^1] ^ 1)]),
			"other session" => Fields(_hostKey.Algorithm, _hostKey.Blob, Sign(RandomNumberGenerator.GetBytes(32), Requests.SERVICE, _hostKey.Algorithm)),
			"client user changed" => Requests.HostBased(_hostKey.Algorithm, _hostKey.Blob, HOST, "bob", signature),
			"client host changed" => Requests.HostBased(_hostKey.Algorithm, _hostKey.Blob, "other.example.com", USER, signature),
			"unsupported algorithm" => Fields("ssh-dss", _hostKey.Blob, Sign(sessionId, Requests.SERVICE, "ssh-dss")),
			"algorithm of another key type" => Fields("rsa-sha2-256", _hostKey.Blob, signature),
			"truncated blob" => Fields(_hostKey.Algorithm, _hostKey.Blob[..^5], signature),
			_ => Fields(_hostKey.Algorithm, _hostKey.Blob, signature),
		};

		Replies.Failure(await session.Client.AuthenticateAsync(USER, METHOD, fields, Token));

		Assert.Empty(rules.Attempts);
	}

	[Theory]
	[InlineData("truncated")]
	[InlineData("algorithm")]
	[InlineData("host-name")]
	[InlineData("signature")]
	[InlineData("bytes left")]
	[Trait("Case", "TC-AUTHHB-017")]
	public async Task MalformedRequest_Disconnects_WithoutAskingTheVerifier(string broken)
	{
		HostRules rules = new(static _ => true);
		await using AuthenticationSession session = await StartAsync(rules);
		PeerDataWriter body = new();
		byte[] fields = broken switch
		{
			"algorithm" => body.WriteUInt32(int.MaxValue).ToArray(),
			"host-name" => body.WriteString(_hostKey.Algorithm).WriteString(_hostKey.Blob).WriteUInt32(int.MaxValue).ToArray(),
			"signature" => body.WriteString(_hostKey.Algorithm).WriteString(_hostKey.Blob).WriteString(HOST).WriteString(USER).WriteUInt32(int.MaxValue).ToArray(),
			"bytes left" => [.. Requests.HostBased(session.Client.SessionId, USER, _hostKey, HOST, USER), 0],
			_ => body.WriteString(_hostKey.Algorithm).WriteString(_hostKey.Blob).ToArray(),
		};

		await session.Client.SendRequestAsync(USER, METHOD, fields, Token);

		SshDisconnectedException ended = await Replies.DisconnectedAsync(session.Client, Token);
		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
		Assert.Empty(rules.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-AUTHHB-016")]
	public async Task HostBasedThenPassword_IsPartialThenSuccess()
	{
		PasswordStore store = new PasswordStore().With(USER, "correct-horse");
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(
			registry => new()
			{
				Methods = [new SshServerHostBasedMethod(registry, new HostRules(static _ => true)), new SshServerPasswordMethod(store, policy: null)],
				Policy = Requirements.Sequence(METHOD, "password"),
			},
			Token);

		SshAuthenticationFailure partial = Replies.Failure(await SendAsync(session, USER, USER), partialSuccess: true);

		Assert.Equal(["password"], partial.Methods);
		Replies.Success(await session.Client.PasswordAsync(USER, "correct-horse", Token));
	}

	private byte[] Sign(ReadOnlyMemory<byte> sessionId, string service, string algorithm) =>
		_hostKey.Sign(Requests.HostBasedData(sessionId, USER, service, _hostKey, HOST, USER), algorithm);

	private static byte[] Fields(string algorithm, byte[] blob, byte[] signature) => Requests.HostBased(algorithm, blob, HOST, USER, signature);

	private Task<SshMessage> SendAsync(AuthenticationSession session, string user, string clientUser) =>
		session.Client.AuthenticateAsync(user, METHOD, Requests.HostBased(session.Client.SessionId, user, _hostKey, HOST, clientUser), Token);

	private Task<AuthenticationSession> StartAsync(HostRules rules) => AuthenticationSession.StartAsync(
		registry => new() { Methods = [new SshServerHostBasedMethod(registry, rules)] },
		Token);
}
