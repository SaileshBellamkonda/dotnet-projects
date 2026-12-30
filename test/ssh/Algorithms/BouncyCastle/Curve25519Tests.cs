// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary><c>curve25519-sha256</c> with the values of RFC 7748 section 6.1, and input a peer must not get through.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Curve25519Tests : IDisposable
{
	private static readonly byte[] _alicePrivate = Convert.FromHexString("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a");
	private static readonly byte[] _alicePublic = Convert.FromHexString("8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a");
	private static readonly byte[] _bobPrivate = Convert.FromHexString("5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb");
	private static readonly byte[] _bobPublic = Convert.FromHexString("de9edb7d7b7dc1b4d35b61c2ece435373f8343c85b78674dadfc7e146f882b4f");
	private static readonly byte[] _shared = Convert.FromHexString("4a5d9d5ba4ce2de1728e3bf480350f25e07e21c947d19e3376f09b3c1e161742");

	private readonly ServiceProvider _provider = AlgorithmHost.Create();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _provider.Dispose();

	[Theory]
	[InlineData("curve25519-sha256")]
	[InlineData("curve25519-sha256@libssh.org")]
	public async Task Client_WithTheKnownKeys_GetsTheKnownSecret(string name)
	{
		ScriptedExchange exchange = new(new FixedRandom(_alicePrivate), Reply(_bobPublic));

		SshKeyExchangeResult result = await AlgorithmHost.KeyExchange(_provider, name).RunClientAsync(exchange, Token);

		Assert.Equal(new PeerDataWriter().WriteString(_alicePublic).ToArray(), Assert.Single(exchange.Sent).Body.ToArray());
		Assert.Equal(_shared, result.SharedSecret.ToArray());
		Assert.Equal(
			new PeerDataWriter().WriteString(ScriptedExchange.HostKey).WriteString(_alicePublic).WriteString(_bobPublic).ToArray(),
			exchange.HashedFields);
		Assert.Equal(ScriptedExchange.Signature, result.HostKeySignature.ToArray());
	}

	[Fact]
	public async Task Server_WithTheKnownKeys_GetsTheKnownSecret()
	{
		ScriptedExchange exchange = new(new FixedRandom(_bobPrivate), Init(_alicePublic));

		SshKeyExchangeResult result = await AlgorithmHost.KeyExchange(_provider, "curve25519-sha256").RunServerAsync(exchange, Token);

		Assert.Equal(_shared, result.SharedSecret.ToArray());
		Assert.Equal(
			new PeerDataWriter().WriteString(ScriptedExchange.HostKey).WriteString(_bobPublic).WriteString(ScriptedExchange.Signature).ToArray(),
			Assert.Single(exchange.Sent).Body.ToArray());
	}

	// RFC 8731 section 3: a key of another length, and a point whose shared secret is all zero, end the exchange.
	[Theory]
	[InlineData("")]
	[InlineData("09000000000000000000000000000000000000000000000000000000000000")]
	[InlineData("090000000000000000000000000000000000000000000000000000000000000000")]
	[InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
	[InlineData("0100000000000000000000000000000000000000000000000000000000000000")]
	public async Task Server_WithAPublicKeyItMustRefuse_EndsTheExchange(string publicKey)
	{
		ScriptedExchange exchange = new(new FixedRandom(_bobPrivate), Init(Convert.FromHexString(publicKey)));

		SshException failure = await Assert.ThrowsAsync<SshException>(
			async () => await AlgorithmHost.KeyExchange(_provider, "curve25519-sha256").RunServerAsync(exchange, Token));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, failure.DisconnectReason);
		Assert.Empty(exchange.Sent);
	}

	[Theory]
	[InlineData(31, "00000020")]
	[InlineData(31, "ffffffff")]
	[InlineData(30, "")]
	public async Task Client_WithABrokenReply_EndsTheExchange(byte number, string body)
	{
		ScriptedExchange exchange = new(new FixedRandom(_alicePrivate), new SshMessage(number, Convert.FromHexString(body)));

		await Assert.ThrowsAsync<SshException>(
			async () => await AlgorithmHost.KeyExchange(_provider, "curve25519-sha256").RunClientAsync(exchange, Token));
	}

	private static SshMessage Init(byte[] publicKey) => new(30, new PeerDataWriter().WriteString(publicKey).ToArray());

	private static SshMessage Reply(byte[] publicKey) => new(31, new PeerDataWriter()
		.WriteString(ScriptedExchange.HostKey).WriteString(publicKey).WriteString(ScriptedExchange.Signature).ToArray());
}
