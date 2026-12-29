// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Authentication.Gssapi.Doubles;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The <c>null</c> host key algorithm: it is never taken but with an exchange that proves the server itself (RFC 4462
/// section 5).
/// </summary>
public sealed partial class GssKexTests
{
	private const string ECDH = "ecdh-sha2-nistp256";
	private const string SHAPED = "x-shaped@contoso.com";

	[Fact]
	[Trait("Case", "TC-GSSAPI-063")]
	public async Task ServerLibrary_WithoutAHostKey_StartsAndIsProvedByGss()
	{
		GssMechanismDouble mechanism = new(new GssScript { Rounds = 1 });
		await using GssServerHost host = await GssServerHost.StartWithoutHostKeyAsync(
			builder => builder.ConfigureAlgorithms(GssRegistration.Preferred(mechanism)),
			Token);

		SshTransport client = await host.ConnectAsync(Token, GssRegistration.Preferred(mechanism));

		Assert.Equal("null", client.Algorithms?.HostKey);
		Assert.True(client.Protection.HasFlag(SshTransportProtections.ServerAuthentication));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-063")]
	public async Task ServerLibrary_WithoutAHostKey_RefusesAClientWithoutSuchAMethod()
	{
		GssMechanismDouble mechanism = new(new GssScript { Rounds = 1 });
		await using GssServerHost host = await GssServerHost.StartWithoutHostKeyAsync(
			builder => builder.ConfigureAlgorithms(GssRegistration.Preferred(mechanism)),
			Token);

		await Assert.ThrowsAsync<SshNegotiationException>(() => host.ConnectAsync(Token));
	}

	[Theory]
	[InlineData(false, ECDH)]
	[InlineData(true, "")]
	[Trait("Case", "TC-GSSAPI-059")]
	public async Task Server_NeverAcceptsNull_ForAnotherExchange(bool hasHostKey, string method)
	{
		ArgumentNullException.ThrowIfNull(method);
		await using TransportPair pair = new();
		SshServerTransportOptions options = new()
		{
			Registry = pair.Registry(GssRegistration.Preferred(new GssMechanismDouble())),
			HostKeys = hasHostKey ? [pair.HostKey] : [],
		};
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		string[][] offered = await OpenAsync(peer);
		// Without a host key: another exchange with null. With one: the GSS exchange with a null the server never listed.
		offered[0] = [method.Length > 0 ? method : "gss-nistp256-sha256-" + Suffix()];
		offered[1] = ["null"];

		await peer.SendPacketAsync(KexInit(offered), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		await Assert.ThrowsAsync<SshNegotiationException>(() => accepting);
	}

	[Theory]
	[InlineData(SshServerProof.Implicit, SshHostKeyCapabilities.None)]
	[InlineData(SshServerProof.HostSignature, SshHostKeyCapabilities.None)]
	[InlineData(SshServerProof.Method, SshHostKeyCapabilities.Signature)]
	[Trait("Case", "TC-GSSAPI-059")]
	public async Task Client_NeitherListsNorTakesNull_ForAMethodThatNeedsAHostKeyProof(SshServerProof proof, SshHostKeyCapabilities needed)
	{
		await using TransportPair pair = new();
		ShapedKeyExchange shaped = new(Method(OneRound)) { Name = SHAPED, ServerProof = proof, RequiredHostKeyCapabilities = needed };
		SshClientTransportOptions options = new()
		{
			Registry = pair.Registry(algorithms => algorithms.AddKeyExchange(OWNER, shaped)),
			HostName = "server.example.com",
			HostKeyVerifier = new GssServerHost.TrustingVerifier(),
		};
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> connecting = SshTransport.ConnectAsync(near, options, Token).AsTask();
		await using ScriptedPeer peer = new(far);
		string[][] offered = await OpenAsync(peer);
		Assert.DoesNotContain("null", offered[1]);
		offered[0] = [SHAPED];
		offered[1] = ["null"];

		await peer.SendPacketAsync(KexInit(offered), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		await Assert.ThrowsAsync<SshNegotiationException>(() => connecting);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-059")]
	public async Task Client_ListsNullLast_OnlyWhileAGssMethodIsRegistered()
	{
		await using TransportPair pair = new();
		List<string[]> offers = [];

		foreach (Action<ISshAlgorithmsBuilder> algorithms in (Action<ISshAlgorithmsBuilder>[])[static _ => { }, GssRegistration.Preferred(new GssMechanismDouble())])
		{
			using CancellationTokenSource abandoned = CancellationTokenSource.CreateLinkedTokenSource(Token);
			SshClientTransportOptions options = new()
			{
				Registry = pair.Registry(algorithms),
				HostName = "server.example.com",
				HostKeyVerifier = new GssServerHost.TrustingVerifier(),
			};
			(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
			Task<SshTransport> connecting = SshTransport.ConnectAsync(near, options, abandoned.Token).AsTask();
			await using ScriptedPeer peer = new(far);
			offers.Add((await OpenAsync(peer))[1]);
			await abandoned.CancelAsync();
			await Ending.OfAsync(connecting);
		}

		Assert.DoesNotContain("null", offers[0]);
		Assert.Equal([.. offers[0], "null"], offers[1]);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-059")]
	public async Task Server_WithoutAHostKeyOrSuchAMethod_IsNotSetUp()
	{
		await using TransportPair pair = new();
		SshServerTransportOptions options = new() { Registry = pair.Registry(static _ => { }), HostKeys = [] };
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		await using ScriptedPeer peer = new(near);

		await Assert.ThrowsAsync<ArgumentException>(() => SshTransport.AcceptAsync(far, options, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-059")]
	public async Task Client_RefusesAHostKey_UnderNull()
	{
		await using TransportPair pair = new();
		byte[] hostKey = new PeerDataWriter().WriteString("ecdsa-sha2-nistp256").WriteString("key").ToArray();
		ShapedKeyExchange claiming = new(Method(OneRound)) { ClaimedHostKey = hostKey };
		SshServerTransportOptions server = new() { Registry = pair.Registry(GssRegistration.Preferred(new GssMechanismDouble(OneRound))), HostKeys = [] };
		SshClientTransportOptions client = new()
		{
			Registry = pair.Registry(algorithms => algorithms.AddKeyExchange(OWNER, claiming)),
			HostName = "server.example.com",
			HostKeyVerifier = new GssServerHost.TrustingVerifier(),
		};
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(far, server, Token).AsTask();

		SshException failure = await Assert.ThrowsAnyAsync<SshException>(() => SshTransport.ConnectAsync(near, client, Token).AsTask());

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, failure.DisconnectReason);
		await Ending.OfAsync(accepting);
		Assert.False(accepting.IsCompletedSuccessfully);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-GSSAPI-059")]
	public async Task ReExchange_UnderNull_NeedsAVerifiedExchangeAgain(bool brokenOnTheServer)
	{
		GssScript unprotected = new() { Rounds = 1, Mutual = false };
		GssMechanismDouble near = new(OneRound) { Later = brokenOnTheServer ? null : unprotected };
		GssMechanismDouble far = new(OneRound) { Later = brokenOnTheServer ? unprotected : null };
		await using TransportPair pair = new();
		SshServerTransportOptions server = new() { Registry = pair.Registry(GssRegistration.Preferred(far)), HostKeys = [] };
		SshClientTransportOptions client = new()
		{
			Registry = pair.Registry(GssRegistration.Preferred(near)),
			HostName = "server.example.com",
			HostKeyVerifier = new GssServerHost.TrustingVerifier(),
		};
		(InMemoryCarrier first, InMemoryCarrier second) = InMemoryCarrier.CreatePair();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(second, server, Token).AsTask();
		await using SshTransport connected = await SshTransport.ConnectAsync(first, client, Token);
		await using SshTransport accepted = await accepting;
		Assert.Equal("null", connected.Algorithms?.HostKey);
		Task serving = Assert.ThrowsAnyAsync<SshException>(() => accepted.ReceiveAsync(Token).AsTask());

		await Ending.OfAsync(connected.RequestKeyExchangeAsync(Token).AsTask());
		await Assert.ThrowsAnyAsync<SshException>(() => connected.ReceiveAsync(Token).AsTask());

		await serving;
		SshTransport failed = brokenOnTheServer ? accepted : connected;
		SshDisconnectedException end = await Assert.ThrowsAnyAsync<SshDisconnectedException>(() => failed.ReceiveAsync(Token).AsTask());
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, end.DisconnectReason);
	}
}
