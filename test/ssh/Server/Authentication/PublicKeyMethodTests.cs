// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The <c>publickey</c> method of the server (RFC 4252 section 7), over the built-in authorized key verifier.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PublicKeyMethodTests : IDisposable
{
	private const string USER = AuthServer.USER;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly MemoryKeyStore _store = new();

	public PublicKeyMethodTests()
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

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AUTHPK-002")]
	[Trait("Case", "TC-AUTHPK-005")]
	public async Task AuthorizedKey_Authenticates_WithOrWithoutAQueryFirst(bool query)
	{
		await using AuthenticationSession session = await StartAsync();

		if (query)
		{
			SshMessage answer = await session.Client.AuthenticateAsync(USER, "publickey", Requests.Query(_key), Token);
			SshPublicKeyFields accepted = SshAuthenticationMessages.ParsePublicKeyAccepted(answer);
			Assert.Equal((_key.Algorithm, Convert.ToBase64String(_key.Blob)), (accepted.Algorithm, Convert.ToBase64String(accepted.PublicKey.Span)));
			Assert.False(session.Login.IsCompleted);
		}

		Replies.Success(await session.Client.PublicKeyAsync(USER, _key, Token));

		SshAuthenticatedUser user = await session.Login;
		Assert.Equal(["publickey"], user.Methods);
		Assert.Equal([_key.Fingerprint], user.KeyFingerprints);
	}

	[Theory]
	[InlineData("unauthorized query")]
	[InlineData("unauthorized key")]
	[InlineData("flipped signature")]
	[InlineData("other session")]
	[InlineData("other user")]
	[InlineData("other service")]
	[InlineData("unsupported algorithm")]
	[InlineData("algorithm of another key type")]
	[InlineData("truncated blob")]
	[InlineData("blob with bytes left")]
	[InlineData("blob with a long field")]
	[Trait("Case", "TC-AUTHPK-004")]
	[Trait("Case", "TC-AUTHPK-006")]
	[Trait("Case", "TC-AUTHPK-007")]
	[Trait("Case", "TC-AUTHPK-008")]
	[Trait("Case", "TC-AUTHPK-010")]
	[Trait("Case", "TC-AUTHPK-011")]
	[Trait("Case", "TC-AUTHPK-013")]
	[Trait("Case", "TC-AUTHPK-014")]
	public async Task RequestThatDoesNotProveAnAuthorizedKey_Fails(string broken)
	{
		using TestKey other = TestKey.Ecdsa();
		_store.With("bob", _key);
		await using AuthenticationSession session = await StartAsync();
		ReadOnlyMemory<byte> sessionId = session.Client.SessionId;
		byte[] longField = [.. _key.Blob];
		BinaryPrimitives.WriteUInt32BigEndian(longField, int.MaxValue);
		byte[] fields = broken switch
		{
			"unauthorized query" => Requests.Query(other),
			"unauthorized key" => Requests.PublicKey(sessionId, USER, other),
			"flipped signature" => Flipped(Requests.PublicKey(sessionId, USER, _key)),
			"other session" => Requests.PublicKey(RandomNumberGenerator.GetBytes(32), USER, _key),
			"other user" => Requests.PublicKey(sessionId, "bob", _key),
			"other service" => Requests.PublicKey(sessionId, USER, _key, "other-service"),
			"unsupported algorithm" => Signed("ssh-dss", sessionId),
			"algorithm of another key type" => Signed("rsa-sha2-256", sessionId),
			"truncated blob" => Requests.Query(_key.Algorithm, _key.Blob[..^5]),
			"blob with bytes left" => Requests.Query(_key.Algorithm, [.. _key.Blob, 1, 2, 3, 4]),
			_ => Requests.Query(_key.Algorithm, longField),
		};

		SshMessage answer = await session.Client.AuthenticateAsync(USER, "publickey", fields, Token);

		Replies.Failure(answer);
		Assert.False(session.Login.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-014")]
	public async Task DeclaredLengthBeyondTheRequest_Disconnects_BeforeAnyLookup()
	{
		await using AuthenticationSession session = await StartAsync();
		byte[] fields = new PeerDataWriter().WriteBoolean(false).WriteString(_key.Algorithm).WriteUInt32(int.MaxValue).WriteRaw([1, 2, 3]).ToArray();

		await session.Client.SendRequestAsync(USER, "publickey", fields, Token);

		SshDisconnectedException ended = await Replies.DisconnectedAsync(session.Client, Token);
		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
		Assert.Empty(_store.Lookups);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-015")]
	public async Task RsaSignatureUnderAnotherName_Fails()
	{
		using TestKey rsa = TestKey.Rsa();
		_store.With(USER, rsa);
		await using AuthenticationSession session = await StartAsync();
		byte[] signature = rsa.Sign(Requests.PublicKeyData(session.Client.SessionId, USER, Requests.SERVICE, rsa.Algorithm, rsa.Blob), "rsa-sha2-512");

		Replies.Failure(await session.Client.AuthenticateAsync(USER, "publickey", Requests.PublicKey(rsa.Algorithm, rsa.Blob, signature), Token));
		Replies.Success(await session.Client.PublicKeyAsync(USER, rsa, Token));
	}

	[Theory]
	[InlineData(1024, false)]
	[InlineData(2047, false)]
	[InlineData(2048, true)]
	[InlineData(16384, true)]
	[InlineData(16385, false)]
	[Trait("Case", "TC-AUTHPK-017")]
	[Trait("Case", "TC-AUTHPK-048")]
	public async Task RsaKey_IsAcceptedOnlyWithinItsSizeLimits(int bits, bool accepted)
	{
		byte[] blob = TestKey.RsaBlobOfSize(bits);
		_store.With(USER, TestKey.AsPublicKey(blob));
		await using AuthenticationSession session = await StartAsync();

		SshMessage answer = await session.Client.AuthenticateAsync(USER, "publickey", Requests.Query("rsa-sha2-256", blob), Token);

		Assert.Equal(accepted ? Replies.PUBLIC_KEY_OK : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AUTHPK-028")]
	public async Task Queries_PastTheLimit_Disconnect(bool authorized)
	{
		using TestKey other = TestKey.Ecdsa();
		TestKey asked = authorized ? _key : other;
		// The attempt limit is higher, so that the query limit is what ends the connection, for refused queries too.
		await using AuthenticationSession session = await StartAsync(new SshLimits { MaximumPublicKeyQueries = 3, MaximumAuthenticationAttempts = 10 });

		int answered = await Replies.UntilDisconnectedAsync(
			4,
			_ => session.Client.AuthenticateAsync(USER, "publickey", Requests.Query(asked), Token),
			authorized ? Replies.PUBLIC_KEY_OK : SshMessageNumbers.USERAUTH_FAILURE);

		Assert.Equal(3, answered);
		Assert.Equal(3, _store.Lookups.Count);
	}

	// A store of a consumer may hand out a key past its expiry; it must not authenticate.
	[Fact]
	[Trait("Case", "TC-AUTHPK-006")]
	public async Task ExpiredKeyOfAStore_Fails()
	{
		await using AuthenticationSession session = await StartAsync(
			new OneKey(new SshAuthorizedKey { Key = _key.PublicKey, Expires = DateTimeOffset.UtcNow.AddMinutes(-1) }));

		Replies.Failure(await session.Client.PublicKeyAsync(USER, _key, Token));
	}

	// The client of these tests is at 192.0.2.10.
	[Theory]
	[InlineData("192.0.2.10", true)]
	[InlineData("192.0.2.11, ::ffff:192.0.2.10", true)]
	[InlineData("192.0.2.11", false)]
	[InlineData("host.example", false)]
	[InlineData("", false)]
	[InlineData("192.0.2.0/24", true)]
	[InlineData("::ffff:192.0.2.0/120", true)]
	[InlineData("198.51.100.0/24", false)]
	// An address with bits beyond the prefix is not read as its whole network.
	[InlineData("192.0.2.11/24", false)]
	[InlineData("192.0.2.0/33", false)]
	[Trait("Case", "TC-PKSUB-014")]
	public async Task KeyWithAFromList_WorksOnlyFromTheAddressesInIt(string from, bool accepted)
	{
		await using AuthenticationSession session = await StartAsync(
			new OneKey(new SshAuthorizedKey { Key = _key.PublicKey, Options = [new SshAuthorizedKeyOption("from", from, IsCritical: true)] }));

		SshMessage answer = await session.Client.PublicKeyAsync(USER, _key, Token);

		Assert.Equal(accepted ? SshMessageNumbers.USERAUTH_SUCCESS : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	private static byte[] Flipped(byte[] fields)
	{
		fields[^1] ^= 1;

		return fields;
	}

	private byte[] Signed(string algorithm, ReadOnlyMemory<byte> sessionId) => Requests.PublicKey(
		algorithm,
		_key.Blob,
		_key.Sign(Requests.PublicKeyData(sessionId, USER, Requests.SERVICE, algorithm, _key.Blob), algorithm));

	private Task<AuthenticationSession> StartAsync(SshLimits? limits = null) => StartAsync(_store, limits);

	private Task<AuthenticationSession> StartAsync(ISshAuthorizedKeyStore store, SshLimits? limits = null) => AuthenticationSession.StartAsync(
		registry => new()
		{
			Methods = [new SshServerPublicKeyMethod(registry, new SshAuthorizedKeyVerifier(store, TimeProvider.System))],
			Limits = limits ?? new SshLimits(),
		},
		Token);

	/// <summary>A store of a consumer that hands out one entry as it is, whatever it restricts.</summary>
	private sealed class OneKey(SshAuthorizedKey entry) : ISshAuthorizedKeyStore
	{
		public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>([entry]);

		public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();

		public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
