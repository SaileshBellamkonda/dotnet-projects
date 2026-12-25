// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Authentication.Gssapi.Doubles;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>GSS methods in a connection: names, negotiation, the host key and re-exchange (RFC 4462, RFC 8732).</summary>
public sealed partial class GssKexTests
{
	private const string OWNER = GssServerHost.OWNER;

	[Theory]
	[InlineData("gss-nistp256-sha256-", 256)]
	[InlineData("gss-nistp384-sha384-", 384)]
	[InlineData("gss-nistp521-sha512-", 521)]
	[Trait("Case", "TC-GSSAPI-040")]
	public void MethodName_EndsInTheDigestOfTheMechanism(string prefix, int bits)
	{
		GssMechanismDouble mechanism = new();
		SshGssKeyExchange method = bits switch
		{
			256 => SshGssKeyExchange.NistP256(mechanism),
			384 => SshGssKeyExchange.NistP384(mechanism),
			_ => SshGssKeyExchange.NistP521(mechanism),
		};

		Assert.Equal(prefix + Suffix(), method.Name);
		Assert.Equal(prefix + Suffix(), SshGssKeyExchange.GetMethodName(prefix, Oids.KerberosV5));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-041")]
	public async Task Package_OffersTheThreeCurvesOnly()
	{
		await using TransportPair pair = new();

		ISshRegistry registry = pair.Registry(GssRegistration.Preferred(new GssMechanismDouble()));

		Assert.Equal(
			["gss-nistp256-sha256-" + Suffix(), "gss-nistp384-sha384-" + Suffix(), "gss-nistp521-sha512-" + Suffix()],
			registry.KeyExchanges.Names.Where(static name => name.StartsWith("gss-", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-042")]
	public async Task PeerThatOffersOnlyARefusedMethod_GetsNoExchange()
	{
		await using TransportPair pair = new();
		SshServerTransportOptions options = new() { Registry = pair.Registry(GssRegistration.Preferred(new GssMechanismDouble())), HostKeys = [pair.HostKey] };
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		string[][] offered = await OpenAsync(peer);
		offered[0] = ["gss-group1-sha1-" + Suffix()];

		await peer.SendPacketAsync(KexInit(offered), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		await Assert.ThrowsAsync<SshNegotiationException>(() => accepting);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-GSSAPI-057")]
	public async Task Server_ListsNull_OnlyWithoutAHostKey(bool hasHostKey)
	{
		await using TransportPair pair = new();
		SshServerTransportOptions options = new()
		{
			Registry = pair.Registry(GssRegistration.Preferred(new GssMechanismDouble())),
			HostKeys = hasHostKey ? [pair.HostKey] : [],
		};
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		using CancellationTokenSource abandoned = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<SshTransport> accepting = SshTransport.AcceptAsync(far, options, abandoned.Token).AsTask();
		await using ScriptedPeer peer = new(near);

		string[] hostKeys = (await OpenAsync(peer))[1];

		if (hasHostKey)
		{
			Assert.NotEmpty(hostKeys);
			Assert.DoesNotContain("null", hostKeys);
		}
		else
		{
			Assert.Equal(["null"], hostKeys);
		}

		await abandoned.CancelAsync();
		await Ending.OfAsync(accepting);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-058")]
	public async Task NullHostKey_WithAGssMethod_Completes()
	{
		await using TransportPair pair = new();

		(SshTransport client, _) = await pair.ConnectAsync(GssRegistration.Preferred(new GssMechanismDouble(OneRound)), Token, hostKeys: false);

		Assert.Equal("null", client.Algorithms?.HostKey);
		Assert.StartsWith("gss-", client.Algorithms?.KeyExchange, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-059")]
	public async Task NullHostKey_WithAnotherMethod_IsNeverAccepted()
	{
		await using TransportPair pair = new();
		SshClientTransportOptions options = new()
		{
			Registry = pair.Registry(GssRegistration.Preferred(new GssMechanismDouble())),
			HostName = "server.example.com",
			HostKeyVerifier = new GssServerHost.TrustingVerifier(),
		};
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> connecting = SshTransport.ConnectAsync(near, options, Token).AsTask();
		await using ScriptedPeer peer = new(far);
		string[][] offered = await OpenAsync(peer);
		offered[0] = ["ecdh-sha2-nistp256"];
		offered[1] = ["null"];

		await peer.SendPacketAsync(KexInit(offered), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		await Assert.ThrowsAsync<SshNegotiationException>(() => connecting);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-GSSAPI-056")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private key owns the key it is given.")]
	public async Task NewHostKey_SeenThroughAGssExchange_IsNoWarning(bool storeHoldsAnotherKey)
	{
		GssMechanismDouble mechanism = new(OneRound);
		using SshEcdsaPrivateKey other = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		KnownHosts store = new();

		if (storeHoldsAnotherKey)
		{
			store.Entries.Add(new SshKnownHost { HostName = "server.example.com", Port = 22, Key = other.PublicKey, Kind = SshKnownHostKind.Trusted });
		}

		await using GssPeerServer server = new(GssRegistration.Preferred(mechanism)) { Verifier = new SshKnownHostVerifier(store) };

		bool connected = await server.ConnectAsync(static _ => SshAuthenticationMessages.Success(), Token, new SshGssapiKeyExClientMethod());

		Assert.True(connected);
		Assert.Single(mechanism.ClientContexts);
	}

	[Theory]
	[InlineData(false, SshKnownHostKind.Trusted, false, SshHostKeyDecision.Unknown)]
	[InlineData(false, SshKnownHostKind.Trusted, true, SshHostKeyDecision.Changed)]
	[InlineData(true, SshKnownHostKind.Trusted, false, SshHostKeyDecision.Trusted)]
	[InlineData(true, SshKnownHostKind.Trusted, true, SshHostKeyDecision.Trusted)]
	[InlineData(true, SshKnownHostKind.Revoked, false, SshHostKeyDecision.Revoked)]
	[Trait("Case", "TC-GSSAPI-056")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private keys own the keys they are given.")]
	public async Task KnownHosts_TakeANewKey_OnlyFromAVerifiedExchange(bool proved, SshKnownHostKind kind, bool holdsAKey, SshHostKeyDecision expected)
	{
		using SshEcdsaPrivateKey shown = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		using SshEcdsaPrivateKey other = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		KnownHosts store = new();

		if (holdsAKey || kind == SshKnownHostKind.Revoked)
		{
			SshPublicKey held = kind == SshKnownHostKind.Revoked ? shown.PublicKey : other.PublicKey;
			store.Entries.Add(new SshKnownHost { HostName = "server.example.com", Port = 22, Key = held, Kind = kind });
		}

		SshHostKeyVerification verification = await new SshKnownHostVerifier(store).VerifyAsync(
			new SshHostKeyContext
			{
				HostName = "server.example.com",
				Port = 22,
				HostKey = shown.PublicKey,
				Algorithm = "ecdsa-sha2-nistp256",
				ServerProvedByKeyExchange = proved,
			},
			Token);

		Assert.Equal(expected, verification.Decision);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-056")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private key owns the key it is given.")]
	public async Task NewHostKey_SeenThroughASignedExchange_IsStillRefused()
	{
		using SshEcdsaPrivateKey other = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		KnownHosts store = new();
		store.Entries.Add(new SshKnownHost { HostName = "server.example.com", Port = 22, Key = other.PublicKey, Kind = SshKnownHostKind.Trusted });
		await using TransportPair pair = new();
		SshServerTransportOptions server = new() { Registry = pair.Registry(static _ => { }), HostKeys = [pair.HostKey] };
		SshClientTransportOptions client = new()
		{
			Registry = pair.Registry(static _ => { }),
			HostName = "server.example.com",
			HostKeyVerifier = new SshKnownHostVerifier(store),
		};
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(far, server, Token).AsTask();

		SshException failure = await Assert.ThrowsAnyAsync<SshException>(() => SshTransport.ConnectAsync(near, client, Token).AsTask());

		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, failure.DisconnectReason);
		await Ending.OfAsync(accepting);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-061")]
	public async Task ReExchange_UsesANewContext_AndKeyExKeepsTheFirst()
	{
		GssMechanismDouble mechanism = new(OneRound);
		await using GssServerHost host = await GssServerHost.StartAsync(
			builder =>
			{
				builder.ConfigureAlgorithms(GssRegistration.Preferred(mechanism));
				builder.AddAuthenticationMethod(OWNER, new SshGssapiKeyExServerMethod(new MapperDouble()));
			},
			Token);
		SshTransport client = await host.ConnectAsync(Token, GssRegistration.Preferred(mechanism));

		await client.RequestKeyExchangeAsync(Token);
		SshGssKeyExchangeState state = Assert.IsType<SshGssKeyExchangeState>(client.KeyExchangeState);
		byte[] mic = state.Context.ComputeIntegrityCode(MethodContext.CoveredBytes("gssapi-keyex", session: client.SessionId.ToArray()));
		await client.SendAsync(
			SshAuthenticationMessages.Request(new SshAuthenticationRequest
			{
				UserName = "alice",
				ServiceName = "ssh-connection",
				MethodName = "gssapi-keyex",
				MethodFields = new PeerDataWriter().WriteString(mic).ToArray(),
			}),
			Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await client.ReceiveAsync(Token)).Number);
		Assert.Equal([false, true], mechanism.ClientContexts.Select(static context => context.IsDisposed));
		Assert.Equal([false, true], mechanism.ServerContexts.Select(static context => context.IsDisposed));
		Assert.Same(mechanism.ClientContexts.First(), state.Context);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-062")]
	public async Task PluggedInFiniteFieldMethod_UsesItsNumbersAndTheContext()
	{
		FiniteFieldMethod method = new("gss-group14-sha256-" + Suffix(), new GssMechanismDouble());
		await using TransportPair pair = new();

		(SshTransport client, _) = await pair.ConnectAsync(algorithms => algorithms.AddKeyExchange(OWNER, method), Token, hostKeys: false);

		Assert.Equal(method.Name, client.Algorithms?.KeyExchange);
		Assert.Equal<byte>([41, 33, 34, 31, 32], method.ReceivedByClient);
		Assert.Equal<byte>([40, 30, 31], method.ReceivedByServer);
	}

	[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "MD5 only forms the method name (RFC 4462 section 2.3).")]
	private static string Suffix() => Convert.ToBase64String(MD5.HashData(Oids.KerberosV5));

	private static byte[] KexInit(string[][] lists)
	{
		PeerDataWriter writer = new PeerDataWriter().WriteByte(SshMessageNumbers.KEXINIT).WriteRaw(new byte[16]);

		foreach (string[] list in lists)
		{
			writer.WriteNameList(list);
		}

		return writer.WriteBoolean(false).WriteUInt32(0).ToArray();
	}

	/// <summary>Exchanges identification strings and returns the name lists of the other side's KEXINIT.</summary>
	private async Task<string[][]> OpenAsync(ScriptedPeer peer)
	{
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		PeerDataReader reader = new(await peer.ReadPacketAsync(Token));
		Assert.Equal(SshMessageNumbers.KEXINIT, reader.ReadByte());

		for (int i = 0; i < 16; i++)
		{
			reader.ReadByte();
		}

		return [.. Enumerable.Range(0, 10).Select(_ => reader.ReadNameList())];
	}

	private sealed class KnownHosts : ISshKnownHostStore
	{
		public List<SshKnownHost> Entries { get; } = [];

		public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([.. Entries.Where(entry => entry.HostName == hostName && entry.Port == port)]);

		public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default)
		{
			Entries.Add(entry);

			return ValueTask.CompletedTask;
		}

		public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(Entries.Remove(entry));

		public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default)
		{
			bool held = Entries.Remove(current);

			if (held)
			{
				Entries.Add(replacement);
			}

			return ValueTask.FromResult(held);
		}
	}
}
