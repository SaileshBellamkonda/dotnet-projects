// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Authentication.Gssapi.Doubles;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>GSS-API key exchange through the public key exchange contract (RFC 4462 section 2, RFC 8732 section 5.1).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class GssKexTests : IDisposable
{
	private static readonly GssScript OneRound = new() { Rounds = 1 };

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public GssKexTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-GSSAPI-043")]
	public async Task Exchange_WithoutAHostKeyMessage_AgreesOnAHashWithAnEmptyKey()
	{
		(ClientKexContext client, ServerKexContext server, SshKeyExchangeResult near, SshKeyExchangeResult far) = await RunAsync(OneRound);

		Assert.Equal([KexNumbers.INIT], client.Sent.Select(static message => message.Number));
		Assert.Equal([KexNumbers.COMPLETE], server.Sent.Select(static message => message.Number));
		Assert.Equal(near.ExchangeHash.ToArray(), far.ExchangeHash.ToArray());
		PeerDataReader fields = new(Assert.Single(client.Hashed).Fields);
		Assert.Empty(fields.ReadString().ToArray());
		Assert.True(near.HostKeyBlob.IsEmpty);
		Assert.IsType<SshGssKeyExchangeState>(near.KeyExchangeState);
		Assert.IsType<SshGssKeyExchangeState>(far.KeyExchangeState);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-044")]
	public async Task PublicKey_OverSeveralRounds_IsSentOnce()
	{
		(ClientKexContext client, _, _, _) = await RunAsync(new GssScript { Rounds = 3 });

		SshMessage[] sent = [.. client.Sent];
		Assert.Equal([KexNumbers.INIT, KexNumbers.CONTINUE, KexNumbers.CONTINUE], sent.Select(static message => message.Number));
		PeerDataReader init = new(sent[0].Body);
		init.ReadString();
		Assert.Equal(65, init.ReadString().Length);
		Assert.Equal(0, init.Remaining);

		foreach (SshMessage later in sent.Skip(1))
		{
			PeerDataReader next = new(later.Body);
			next.ReadString();
			Assert.Equal(0, next.Remaining);
		}
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-045")]
	public async Task MissingClientKey_FailsTheExchange()
	{
		SshGssKeyExchange method = Method(OneRound);
		ServerKexContext server = new(method.Messages);
		server.Push(KexNumbers.INIT, new PeerDataWriter().WriteString("c1").WriteString(Array.Empty<byte>()));

		await AssertFailsAsync(method.RunServerAsync(server, Token).AsTask());
	}

	[Theory]
	[InlineData(false, true)]
	[Trait("Case", "TC-GSSAPI-046")]
	public Task Client_WithoutMutualAuthentication_Fails(bool mutual, bool integrity) => AssertClientRefusesContextAsync(mutual, integrity);

	[Theory]
	[InlineData(true, false)]
	[Trait("Case", "TC-GSSAPI-047")]
	public Task Client_WithoutIntegrity_Fails(bool mutual, bool integrity) => AssertClientRefusesContextAsync(mutual, integrity);

	[Fact]
	[Trait("Case", "TC-GSSAPI-011")]
	public async Task Address_AsTheHostName_FailsTheExchange_WithoutAContext()
	{
		GssMechanismDouble mechanism = new(OneRound);
		SshGssKeyExchange method = SshGssKeyExchange.NistP256(mechanism);
		ClientKexContext client = new(method.Messages) { HostName = "192.0.2.1" };

		await AssertFailsAsync(method.RunClientAsync(client, Token).AsTask());

		Assert.Empty(mechanism.ClientContexts);
		Assert.Empty(client.Sent);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-048")]
	public async Task CompressedPoint_FailsTheExchange()
	{
		using ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		byte[] point = Point(key);
		byte[] compressed = [(byte)(2 | (point[^1] & 1)), .. point[1..33]];

		await AssertPeerPointRefusedAsync(compressed);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-049")]
	public async Task PointOffTheCurve_FailsBeforeAnySecret()
	{
		using ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		byte[] point = Point(key);
		point[^1] ^= 1;

		await AssertPeerPointRefusedAsync(point);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-050")]
	public async Task Secret_WithItsTopBitSet_IsHashedAsMpint()
	{
		SshGssKeyExchange method = Method(OneRound);
		ClientKexContext client = new(method.Messages);
		Task<SshKeyExchangeResult> run = method.RunClientAsync(client, Token).AsTask();
		byte[] clientPoint = ReadInitPoint(await client.NextAsync(run, Token));
		(byte[] serverPoint, byte[] secret) = SecretWithTopBit(clientPoint);
		byte[] fields = new PeerDataWriter().WriteString(Array.Empty<byte>()).WriteString(clientPoint).WriteString(serverPoint).ToArray();

		client.Push(KexNumbers.COMPLETE, Complete(serverPoint, GssContextDouble.Code(KexContext.Hash(fields, secret))));
		SshKeyExchangeResult result = await run;

		Assert.Equal(SshSharedSecretEncoding.Mpint, method.SharedSecretEncoding);
		(byte[] hashed, byte[] raw) = Assert.Single(client.Hashed);
		Assert.Equal(fields, hashed);
		Assert.Equal(secret, raw);
		Assert.Equal(secret, result.SharedSecret.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-051")]
	public async Task WrongMicOfTheServer_FailsTheExchange()
	{
		SshGssKeyExchange method = Method(OneRound);
		ClientKexContext client = new(method.Messages);
		Task<SshKeyExchangeResult> run = method.RunClientAsync(client, Token).AsTask();
		await client.NextAsync(run, Token);
		using ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		byte[] wrong = GssContextDouble.Code("another hash"u8);

		client.Push(KexNumbers.COMPLETE, Complete(Point(key), wrong));

		await AssertFailsAsync(run);
		Assert.Single(client.Sent);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-052")]
	public async Task Continue_AfterTheClientContextCompleted_Fails()
	{
		SshGssKeyExchange method = Method(new GssScript { Rounds = 1, ClientCompletesWithToken = true });
		ClientKexContext client = new(method.Messages);
		Task<SshKeyExchangeResult> run = method.RunClientAsync(client, Token).AsTask();
		await client.NextAsync(run, Token);

		client.Push(KexNumbers.CONTINUE, new PeerDataWriter().WriteString("s1"));

		await AssertFailsAsync(run);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-053")]
	public async Task Complete_ThatLeavesTheContextIncomplete_Fails()
	{
		SshGssKeyExchange method = Method(new GssScript { Rounds = 2 });
		ClientKexContext client = new(method.Messages);
		Task<SshKeyExchangeResult> run = method.RunClientAsync(client, Token).AsTask();
		await client.NextAsync(run, Token);
		using ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);

		client.Push(KexNumbers.COMPLETE, Complete(Point(key), new byte[32]));

		await AssertFailsAsync(run);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-054")]
	public async Task ErrorMessageAndToken_FailTheExchange_WithTheTextEscaped()
	{
		SshGssError error = new() { MajorStatus = 1, MinorStatus = 2, Message = "no key\u001b[2J\nforged" };
		SshGssKeyExchange server = Method(new GssScript { Rounds = 1, ServerError = error });
		SshGssKeyExchange client = Method(OneRound);
		ClientKexContext near = new(client.Messages);
		ServerKexContext far = new(server.Messages);
		Task<SshKeyExchangeResult> clientRun = client.RunClientAsync(near, Token).AsTask();
		SshMessage init = await near.NextAsync(clientRun, Token);
		far.Push(init.Number, new PeerDataWriter().WriteRaw(init.Body.Span));

		await AssertFailsAsync(server.RunServerAsync(far, Token).AsTask());
		foreach (SshMessage message in far.Sent)
		{
			near.Push(message.Number, new PeerDataWriter().WriteRaw(message.Body.Span));
		}

		SshException failure = await AssertFailsAsync(clientRun);
		Assert.Equal([KexNumbers.ERROR, KexNumbers.CONTINUE], far.Sent.Select(static message => message.Number));
		Assert.Contains("forged", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain('\u001b', failure.Message);
		Assert.DoesNotContain("\nforged", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-055")]
	public async Task HostKeyMessage_IsHashedByBothSides()
	{
		byte[] hostKey = new PeerDataWriter().WriteString("ecdsa-sha2-nistp256").WriteString("key").ToArray();

		(ClientKexContext client, ServerKexContext server, SshKeyExchangeResult near, _) = await RunAsync(OneRound, hostKey);

		Assert.Equal([KexNumbers.HOSTKEY, KexNumbers.COMPLETE], server.Sent.Select(static message => message.Number));
		Assert.Equal(hostKey, near.HostKeyBlob.ToArray());

		foreach (KexContext side in (KexContext[])[client, server])
		{
			Assert.Equal(hostKey, new PeerDataReader(Assert.Single(side.Hashed).Fields).ReadString().ToArray());
		}
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-060")]
	public async Task Client_FailsAtTheEleventhRound()
	{
		SshGssKeyExchange method = Method(new GssScript { Rounds = 100 });
		ClientKexContext client = new(method.Messages);
		Task<SshKeyExchangeResult> run = method.RunClientAsync(client, Token).AsTask();

		for (int round = 1; round <= 10; round++)
		{
			await client.NextAsync(run, Token);
			client.Push(KexNumbers.CONTINUE, new PeerDataWriter().WriteString($"s{round}"));
		}

		await AssertFailsAsync(run);
		Assert.Equal(10, client.Sent.Count);
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[Trait("Case", "TC-GSSAPI-046")]
	public async Task Server_WithoutMutualAuthenticationOrIntegrity_Fails(bool mutual, bool integrity)
	{
		SshGssKeyExchange method = Method(new GssScript { Rounds = 1, Mutual = mutual, Integrity = integrity });
		ServerKexContext server = new(method.Messages);
		using ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		server.Push(KexNumbers.INIT, new PeerDataWriter().WriteString("c1").WriteString(Point(key)));

		await AssertFailsAsync(method.RunServerAsync(server, Token).AsTask());

		Assert.Empty(server.Sent);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-GSSAPI-046")]
	public async Task Client_AsksForMutualAuthentication_AndDelegationOnlyWhenSet(bool delegated)
	{
		GssMechanismDouble mechanism = new(OneRound);
		SshGssKeyExchange method = SshGssKeyExchange.NistP256(mechanism, new SshGssKeyExchangeOptions { DelegateCredentials = delegated });
		ClientKexContext client = new(method.Messages);
		using CancellationTokenSource abandoned = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<SshKeyExchangeResult> run = method.RunClientAsync(client, abandoned.Token).AsTask();
		await client.NextAsync(run, Token);

		SshGssClientContextOptions options = Assert.Single(mechanism.ClientOptions);
		Assert.True(options.RequireMutualAuthentication);
		Assert.Equal(delegated, options.DelegateCredentials);
		Assert.Equal("host@server.example.com", options.TargetName);

		await abandoned.CancelAsync();
		await Ending.OfAsync(run);
		Assert.True(Assert.Single(mechanism.ClientContexts).IsDisposed);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-060")]
	public async Task Server_FailsAtTheEleventhToken()
	{
		SshGssKeyExchange method = Method(new GssScript { Rounds = 100 });
		ServerKexContext server = new(method.Messages);
		using ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		server.Push(KexNumbers.INIT, new PeerDataWriter().WriteString("c1").WriteString(Point(key)));

		for (int token = 2; token <= 11; token++)
		{
			server.Push(KexNumbers.CONTINUE, new PeerDataWriter().WriteString($"c{token}"));
		}

		await AssertFailsAsync(method.RunServerAsync(server, Token).AsTask());

		Assert.Equal(10, server.Sent.Count);
	}

	private static SshGssKeyExchange Method(GssScript script) => SshGssKeyExchange.NistP256(new GssMechanismDouble(script));

	private static byte[] Point(ECDiffieHellman key)
	{
		ECPoint point = key.ExportParameters(includePrivateParameters: false).Q;

		return [4, .. point.X!, .. point.Y!];
	}

	private static byte[] ReadInitPoint(SshMessage init)
	{
		Assert.Equal(KexNumbers.INIT, init.Number);
		PeerDataReader reader = new(init.Body);
		reader.ReadString();

		return reader.ReadString().ToArray();
	}

	private static PeerDataWriter Complete(byte[] point, byte[] integrityCode) =>
		new PeerDataWriter().WriteString(point).WriteString(integrityCode).WriteBoolean(true).WriteString("s1");

	/// <summary>Makes server keys until the secret shared with the client has its top bit set.</summary>
	private static (byte[] Point, byte[] Secret) SecretWithTopBit(byte[] clientPoint)
	{
		using ECDiffieHellman client = ECDiffieHellman.Create(new ECParameters
		{
			Curve = ECCurve.NamedCurves.nistP256,
			Q = new ECPoint { X = clientPoint[1..33], Y = clientPoint[33..] },
		});

		while (true)
		{
			using ECDiffieHellman server = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
			byte[] secret = server.DeriveRawSecretAgreement(client.PublicKey);

			if (secret[0] >= 0x80)
			{
				return (Point(server), secret);
			}
		}
	}

	private static async Task<SshException> AssertFailsAsync(Task run)
	{
		SshException failure = await Assert.ThrowsAsync<SshException>(() => run);
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, failure.DisconnectReason);

		return failure;
	}

	private async Task<(ClientKexContext Client, ServerKexContext Server, SshKeyExchangeResult Near, SshKeyExchangeResult Far)> RunAsync(
		GssScript script,
		byte[]? hostKey = null)
	{
		SshGssKeyExchange method = Method(script);
		ClientKexContext client = new(method.Messages);
		ServerKexContext server = new(method.Messages) { HostKeyBlob = hostKey ?? [] };
		Task<SshKeyExchangeResult> near = method.RunClientAsync(client, Token).AsTask();
		Task<SshKeyExchangeResult> far = method.RunServerAsync(server, Token).AsTask();

		await KexContext.LinkAsync(client, server, near, far, Token);

		return (client, server, await near, await far);
	}

	private async Task AssertClientRefusesContextAsync(bool mutual, bool integrity)
	{
		SshGssKeyExchange method = Method(new GssScript { Rounds = 1, Mutual = mutual, Integrity = integrity });
		ClientKexContext client = new(method.Messages);
		Task<SshKeyExchangeResult> run = method.RunClientAsync(client, Token).AsTask();
		byte[] clientPoint = ReadInitPoint(await client.NextAsync(run, Token));
		(byte[] serverPoint, byte[] secret) = SecretWithTopBit(clientPoint);
		byte[] fields = new PeerDataWriter().WriteString(Array.Empty<byte>()).WriteString(clientPoint).WriteString(serverPoint).ToArray();

		// The integrity code is right, so only what the context lacks can fail the exchange.
		client.Push(KexNumbers.COMPLETE, Complete(serverPoint, GssContextDouble.Code(KexContext.Hash(fields, secret))));

		await AssertFailsAsync(run);
	}

	/// <summary>Gives the point to a server as the client's key and to a client as the server's.</summary>
	private async Task AssertPeerPointRefusedAsync(byte[] point)
	{
		SshGssKeyExchange method = Method(OneRound);
		ServerKexContext server = new(method.Messages);
		server.Push(KexNumbers.INIT, new PeerDataWriter().WriteString("c1").WriteString(point));
		await AssertFailsAsync(method.RunServerAsync(server, Token).AsTask());
		ClientKexContext client = new(method.Messages);
		Task<SshKeyExchangeResult> run = method.RunClientAsync(client, Token).AsTask();
		await client.NextAsync(run, Token);

		client.Push(KexNumbers.COMPLETE, Complete(point, new byte[32]));

		await AssertFailsAsync(run);
		Assert.Empty(server.Hashed);
		Assert.Empty(client.Hashed);
	}
}
