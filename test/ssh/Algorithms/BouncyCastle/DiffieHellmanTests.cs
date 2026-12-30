// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>The fixed groups of RFC 4253 section 8 and RFC 8268, against the primes of RFC 3526 computed from their formula.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DiffieHellmanTests : IDisposable
{
	private static readonly byte[] _random = [.. Enumerable.Repeat((byte)0x2B, 64)];

	private readonly ServiceProvider _provider = AlgorithmHost.Create();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// The exponent the fixed bytes give: their top bit is set.
	private static BigInteger Exponent => new([0xAB, .. _random[1..]], isUnsigned: true, isBigEndian: true);

	public void Dispose() => _provider.Dispose();

	[Theory]
	[InlineData("diffie-hellman-group1-sha1", 1024, 20)]
	[InlineData("diffie-hellman-group14-sha1", 2048, 20)]
	[InlineData("diffie-hellman-group14-sha256", 2048, 32)]
	[InlineData("diffie-hellman-group16-sha512", 4096, 64)]
	[InlineData("diffie-hellman-group18-sha512", 8192, 64)]
	public async Task Client_UsesTheGroupOfItsName(string name, int bits, int hashLength)
	{
		BigInteger p = Rfc3526.Prime(bits);
		BigInteger f = BigInteger.ModPow(2, 12345, p);
		BigInteger e = BigInteger.ModPow(2, Exponent, p);
		ScriptedExchange exchange = new(new FixedRandom(_random), Reply(Rfc3526.Mpint(f)));
		ISshKeyExchangeAlgorithm method = AlgorithmHost.KeyExchange(_provider, name);

		SshKeyExchangeResult result = await method.RunClientAsync(exchange, Token);

		SshMessage init = Assert.Single(exchange.Sent);
		Assert.Equal(30, init.Number);
		Assert.Equal(new PeerDataWriter().WriteString(Rfc3526.Mpint(e)).ToArray(), init.Body.ToArray());
		Assert.Equal(BigInteger.ModPow(f, Exponent, p).ToByteArray(isUnsigned: true, isBigEndian: true), result.SharedSecret.ToArray());
		Assert.Equal(
			new PeerDataWriter().WriteString(ScriptedExchange.HostKey).WriteString(Rfc3526.Mpint(e)).WriteString(Rfc3526.Mpint(f)).ToArray(),
			exchange.HashedFields);
		Assert.Equal(hashLength, result.ExchangeHash.Length);
		Assert.Equal(hashLength, method.Hash.HashLength);
	}

	[Fact]
	public async Task Server_AnswersWithItsValueAndSignature()
	{
		BigInteger p = Rfc3526.Prime(2048);
		BigInteger e = BigInteger.ModPow(2, 12345, p);
		ScriptedExchange exchange = new(new FixedRandom(_random), Init(Rfc3526.Mpint(e)));

		SshKeyExchangeResult result = await AlgorithmHost.KeyExchange(_provider, "diffie-hellman-group14-sha256").RunServerAsync(exchange, Token);

		Assert.Equal(BigInteger.ModPow(e, Exponent, p).ToByteArray(isUnsigned: true, isBigEndian: true), result.SharedSecret.ToArray());
		Assert.Equal(
			new PeerDataWriter()
				.WriteString(ScriptedExchange.HostKey)
				.WriteString(Rfc3526.Mpint(BigInteger.ModPow(2, Exponent, p)))
				.WriteString(ScriptedExchange.Signature)
				.ToArray(),
			Assert.Single(exchange.Sent).Body.ToArray());
	}

	// RFC 8268 section 4: 1 < e < p - 1, and the mpint form of RFC 4251 section 5.
	[Theory]
	[InlineData("zero")]
	[InlineData("one")]
	[InlineData("minus one")]
	[InlineData("p minus one")]
	[InlineData("p")]
	[InlineData("p plus one")]
	[InlineData("negative")]
	[InlineData("leading zero")]
	[InlineData("too long")]
	public async Task Server_WithAPublicValueItMustRefuse_EndsTheExchange(string value)
	{
		ScriptedExchange exchange = new(new FixedRandom(_random), Init(Hostile(value)));

		SshException failure = await Assert.ThrowsAsync<SshException>(
			async () => await AlgorithmHost.KeyExchange(_provider, "diffie-hellman-group14-sha256").RunServerAsync(exchange, Token));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, failure.DisconnectReason);
		Assert.Empty(exchange.Sent);
	}

	[Theory]
	[InlineData("zero")]
	[InlineData("one")]
	[InlineData("p minus one")]
	[InlineData("p")]
	[InlineData("negative")]
	[InlineData("leading zero")]
	public async Task Client_WithAPublicValueItMustRefuse_EndsTheExchange(string value)
	{
		ScriptedExchange exchange = new(new FixedRandom(_random), Reply(Hostile(value)));

		await Assert.ThrowsAsync<SshException>(
			async () => await AlgorithmHost.KeyExchange(_provider, "diffie-hellman-group14-sha256").RunClientAsync(exchange, Token));
	}

	[Fact]
	public async Task Server_WithBytesAfterTheValue_EndsTheExchange()
	{
		byte[] body = [.. new PeerDataWriter().WriteString(Rfc3526.Mpint(4)).ToArray(), 0];
		ScriptedExchange exchange = new(new FixedRandom(_random), new SshMessage(30, body));

		await Assert.ThrowsAsync<SshException>(
			async () => await AlgorithmHost.KeyExchange(_provider, "diffie-hellman-group14-sha256").RunServerAsync(exchange, Token));
	}

	private static byte[] Hostile(string value)
	{
		BigInteger p = Rfc3526.Prime(2048);
		return value switch
		{
			"zero" => [],
			"one" => [1],
			"minus one" => [0xFF],
			"p minus one" => Rfc3526.Mpint(p - 1),
			"p" => Rfc3526.Mpint(p),
			"p plus one" => Rfc3526.Mpint(p + 1),
			"negative" => [0x80, 1],
			"leading zero" => [0, 4],
			"too long" => Rfc3526.Mpint(BigInteger.One << 4000),
			_ => throw new ArgumentOutOfRangeException(nameof(value)),
		};
	}

	private static SshMessage Init(byte[] e) => new(30, new PeerDataWriter().WriteString(e).ToArray());

	private static SshMessage Reply(byte[] f) => new(31, new PeerDataWriter()
		.WriteString(ScriptedExchange.HostKey).WriteString(f).WriteString(ScriptedExchange.Signature).ToArray());
}
