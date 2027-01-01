// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>Group exchange of RFC 4419 with the size bounds of RFC 8270.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GroupExchangeTests : IDisposable
{
	private const string NAME = "diffie-hellman-group-exchange-sha256";

	private static readonly byte[] _random = [.. Enumerable.Repeat((byte)0x2B, 64)];

	private readonly ServiceProvider _provider = AlgorithmHost.Create();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static BigInteger Exponent => new([0xAB, .. _random[1..]], isUnsigned: true, isBigEndian: true);

	public void Dispose() => _provider.Dispose();

	[Theory]
	[InlineData(2048u, 3072u, 8192u, 3072)]
	[InlineData(1024u, 1024u, 8192u, 2048)]
	[InlineData(1024u, 2000u, 8192u, 2048)]
	[InlineData(2048u, 5000u, 8192u, 6144)]
	[InlineData(2048u, 5000u, 5000u, 4096)]
	[InlineData(8192u, 8192u, 8192u, 8192)]
	[InlineData(3072u, 3072u, 3072u, 3072)]
	[InlineData(2048u, 16384u, 16384u, 8192)]
	public async Task Server_ChoosesAGroupWithinTheBounds(uint minimum, uint preferred, uint maximum, int bits)
	{
		BigInteger p = Rfc3526.Prime(bits);
		BigInteger e = BigInteger.ModPow(2, 12345, p);
		ScriptedExchange exchange = new(new FixedRandom(_random), Request(minimum, preferred, maximum), Init(Rfc3526.Mpint(e)));

		SshKeyExchangeResult result = await AlgorithmHost.KeyExchange(_provider, NAME).RunServerAsync(exchange, Token);

		Assert.Equal(31, exchange.Sent[0].Number);
		Assert.Equal(new PeerDataWriter().WriteString(Rfc3526.Mpint(p)).WriteString(Rfc3526.Mpint(2)).ToArray(), exchange.Sent[0].Body.ToArray());
		Assert.Equal(33, exchange.Sent[1].Number);
		Assert.Equal(BigInteger.ModPow(e, Exponent, p).ToByteArray(isUnsigned: true, isBigEndian: true), result.SharedSecret.ToArray());
		Assert.Equal(
			Fields(minimum, preferred, maximum, p, e, BigInteger.ModPow(2, Exponent, p)),
			exchange.HashedFields);
	}

	// RFC 8270 section 3 and RFC 4419 section 3: no group below 2048 bits or above what the client takes.
	[Theory]
	[InlineData(1024u, 1024u, 1536u)]
	[InlineData(1024u, 1024u, 1024u)]
	[InlineData(9000u, 9000u, 10000u)]
	[InlineData(2500u, 2600u, 3000u)]
	[InlineData(4096u, 2048u, 8192u)]
	[InlineData(2048u, 8192u, 4096u)]
	public async Task Server_WithSizesItCannotServe_EndsTheExchange(uint minimum, uint preferred, uint maximum)
	{
		ScriptedExchange exchange = new(new FixedRandom(_random), Request(minimum, preferred, maximum));

		SshException failure = await Assert.ThrowsAsync<SshException>(
			async () => await AlgorithmHost.KeyExchange(_provider, NAME).RunServerAsync(exchange, Token));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, failure.DisconnectReason);
		Assert.Empty(exchange.Sent);
	}

	[Theory]
	[InlineData(NAME, 32)]
	[InlineData("diffie-hellman-group-exchange-sha1", 20)]
	public async Task Client_AsksForSafeSizesAndHashesTheGroup(string name, int hashLength)
	{
		BigInteger p = Rfc3526.Prime(3072);
		BigInteger f = BigInteger.ModPow(2, 12345, p);
		ScriptedExchange exchange = new(new FixedRandom(_random), Group(Rfc3526.Mpint(p), [2]), Reply(Rfc3526.Mpint(f)));

		SshKeyExchangeResult result = await AlgorithmHost.KeyExchange(_provider, name).RunClientAsync(exchange, Token);

		BigInteger e = BigInteger.ModPow(2, Exponent, p);
		Assert.Equal(34, exchange.Sent[0].Number);
		Assert.Equal(new PeerDataWriter().WriteUInt32(2048).WriteUInt32(3072).WriteUInt32(8192).ToArray(), exchange.Sent[0].Body.ToArray());
		Assert.Equal(32, exchange.Sent[1].Number);
		Assert.Equal(BigInteger.ModPow(f, Exponent, p).ToByteArray(isUnsigned: true, isBigEndian: true), result.SharedSecret.ToArray());
		Assert.Equal(Fields(2048, 3072, 8192, p, e, f), exchange.HashedFields);
		Assert.Equal(hashLength, result.ExchangeHash.Length);
	}

	[Theory]
	[InlineData("1024 bits")]
	[InlineData("8200 bits")]
	[InlineData("20000 bits")]
	[InlineData("even")]
	[InlineData("negative")]
	[InlineData("generator 0")]
	[InlineData("generator 1")]
	[InlineData("generator p minus one")]
	[InlineData("generator p")]
	public async Task Client_WithAGroupItMustRefuse_EndsTheExchange(string what)
	{
		BigInteger p = Rfc3526.Prime(2048);
		byte[] modulus = what switch
		{
			"1024 bits" => Rfc3526.Mpint(Rfc3526.Prime(1024)),
			"8200 bits" => Rfc3526.Mpint((BigInteger.One << 8199) + 1),
			"20000 bits" => Rfc3526.Mpint((BigInteger.One << 19999) + 1),
			"even" => Rfc3526.Mpint(p - 1),
			"negative" => Rfc3526.Mpint(-p),
			_ => Rfc3526.Mpint(p),
		};
		byte[] generator = what switch
		{
			"generator 0" => [],
			"generator 1" => [1],
			"generator p minus one" => Rfc3526.Mpint(p - 1),
			"generator p" => Rfc3526.Mpint(p),
			_ => [2],
		};
		ScriptedExchange exchange = new(new FixedRandom(_random), Group(modulus, generator));

		SshException failure = await Assert.ThrowsAsync<SshException>(
			async () => await AlgorithmHost.KeyExchange(_provider, NAME).RunClientAsync(exchange, Token));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, failure.DisconnectReason);
		Assert.Single(exchange.Sent);
	}

	private static byte[] Fields(uint minimum, uint preferred, uint maximum, BigInteger p, BigInteger e, BigInteger f) => new PeerDataWriter()
		.WriteString(ScriptedExchange.HostKey)
		.WriteUInt32(minimum).WriteUInt32(preferred).WriteUInt32(maximum)
		.WriteString(Rfc3526.Mpint(p)).WriteString(Rfc3526.Mpint(2))
		.WriteString(Rfc3526.Mpint(e)).WriteString(Rfc3526.Mpint(f))
		.ToArray();

	private static SshMessage Request(uint minimum, uint preferred, uint maximum) =>
		new(34, new PeerDataWriter().WriteUInt32(minimum).WriteUInt32(preferred).WriteUInt32(maximum).ToArray());

	private static SshMessage Group(byte[] p, byte[] g) => new(31, new PeerDataWriter().WriteString(p).WriteString(g).ToArray());

	private static SshMessage Init(byte[] e) => new(32, new PeerDataWriter().WriteString(e).ToArray());

	private static SshMessage Reply(byte[] f) => new(33, new PeerDataWriter()
		.WriteString(ScriptedExchange.HostKey).WriteString(f).WriteString(ScriptedExchange.Signature).ToArray());
}
