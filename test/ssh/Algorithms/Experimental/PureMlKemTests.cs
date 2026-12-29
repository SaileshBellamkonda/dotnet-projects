// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Experimental.Doubles;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>Key exchange with ML-KEM alone (draft-harrison-sshm-mlkem-04).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PureMlKemTests : IDisposable
{
	private const string NO_MLKEM = "The platform has no ML-KEM.";

	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ServiceProvider _provider = Ends.With(algorithms => algorithms.AddPureMlKem(Ends.OWNER));

	public PureMlKemTests()
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);
		_cts.CancelAfter(TimeSpan.FromSeconds(30));
	}

	private CancellationToken Token => _cts.Token;

	private ISshRegistry Registry => Ends.Registry(_provider);

	public void Dispose()
	{
		_provider.Dispose();
		_cts.Dispose();
	}

	[Theory]
	[InlineData("mlkem512-sha256")]
	[InlineData("mlkem768-sha256")]
	[InlineData("mlkem1024-sha384")]
	[Trait("Case", "TC-PQ-019")]
	public async Task Server_UsesTheSecretAsAString(string method)
	{
		using SshEcdsaPrivateKey hostKey = TestKeys.Ecdsa();
		using MLKem key = MLKem.GenerateKey(KexPeer.ParameterSet(method));
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions options = new() { Registry = Registry, HostKeys = [hostKey] };
		Task<SshTransport> server = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		byte[] mine = System.Text.Encoding.ASCII.GetBytes(ScriptedPeer.IDENTIFICATION);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		byte[] theirs = await KexPeer.ReadIdentificationAsync(peer, Token);
		byte[] offer = KexPeer.KexInit([method, "ext-info-c"]);
		byte[] theirOffer = await peer.ReadPacketAsync(Token);
		await peer.SendPacketAsync(offer, Token);
		byte[] init = key.ExportEncapsulationKey();

		await peer.SendPacketAsync(new PeerDataWriter().WriteByte(KexPeer.INIT).WriteString(init).ToArray(), Token);

		PeerDataReader reply = new(await peer.ReadPacketAsync(Token));
		Assert.Equal(KexPeer.REPLY, reply.ReadByte());
		byte[] blob = reply.ReadString().ToArray();
		byte[] ciphertext = reply.ReadString().ToArray();
		byte[] signature = reply.ReadString().ToArray();
		Assert.Equal(0, reply.Remaining);
		byte[] secret = key.Decapsulate(ciphertext);
		byte[] hash = KexPeer.ExchangeHash(method, mine, theirs, offer, theirOffer, blob, init, ciphertext, secret);
		Assert.True(ScriptedHostKey.Verify(blob, hash, signature));
		Assert.Equal((byte[])[KexPeer.NEWKEYS], await peer.ReadPacketAsync(Token));
		await peer.SendPacketAsync((byte[])[KexPeer.NEWKEYS], Token);
		byte[] first = await KexPeer.ReadFirstEncryptedAsync(
			peer,
			KexPeer.Derive(method, secret, hash, 'D', 32),
			KexPeer.Derive(method, secret, hash, 'B', 12),
			Token);
		Assert.Equal(SshMessageNumbers.EXT_INFO, first[0]);
		await using SshTransport connected = await server;
		Assert.Equal(hash, connected.SessionId.ToArray());
	}

	[Theory]
	[InlineData("mlkem512-sha256")]
	[InlineData("mlkem768-sha256")]
	[InlineData("mlkem1024-sha384")]
	[Trait("Case", "TC-PQ-019")]
	public async Task Client_UsesTheSecretAsAString(string method)
	{
		using ScriptedHostKey hostKey = new();
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> client = ConnectClientAsync(near);
		await using ScriptedPeer peer = new(far);
		(byte[] init, byte[][] exchanged) = await StartServerSideAsync(peer, method);
		using MLKem theirs = MLKem.ImportEncapsulationKey(KexPeer.ParameterSet(method), init);
		theirs.Encapsulate(out byte[] ciphertext, out byte[] secret);
		byte[] hash = KexPeer.ExchangeHash(method, [.. exchanged, hostKey.Blob, init, ciphertext, secret]);

		await peer.SendPacketAsync(Reply(hostKey, ciphertext, hash), Token);

		Assert.Equal((byte[])[KexPeer.NEWKEYS], await peer.ReadPacketAsync(Token));
		await peer.SendPacketAsync((byte[])[KexPeer.NEWKEYS], Token);
		await using SshTransport connected = await client;
		Task requesting = connected.RequestServiceAsync("ssh-userauth", Token).AsTask();
		byte[] first = await KexPeer.ReadFirstEncryptedAsync(
			peer,
			KexPeer.Derive(method, secret, hash, 'C', 32),
			KexPeer.Derive(method, secret, hash, 'A', 12),
			Token);
		Assert.Equal(SshMessageNumbers.SERVICE_REQUEST, first[0]);
		Assert.Equal(hash, connected.SessionId.ToArray());
		await peer.DisposeAsync();
		await IgnoreFailureAsync(requesting);
	}

	[Theory]
	[InlineData("short")]
	[InlineData("long")]
	[InlineData("modulus")]
	[Trait("Case", "TC-PQ-020")]
	public async Task BadEncapsulationKey_EndsTheExchange(string fault)
	{
		using SshEcdsaPrivateKey hostKey = TestKeys.Ecdsa();
		using MLKem key = MLKem.GenerateKey(MLKemAlgorithm.MLKem768);
		byte[] good = key.ExportEncapsulationKey();
		byte[] init = fault switch
		{
			"short" => good[..^1],
			"long" => [.. good, 0],
			_ => [0xff, (byte)(good[1] | 0x0f), .. good[2..]],
		};
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions options = new() { Registry = Registry, HostKeys = [hostKey] };
		Task<SshTransport> server = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		await peer.ReadPacketAsync(Token);
		await peer.SendPacketAsync(KexPeer.KexInit(["mlkem768-sha256"]), Token);

		await peer.SendPacketAsync(new PeerDataWriter().WriteByte(KexPeer.INIT).WriteString(init).ToArray(), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(() => server);
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, ended.Disconnect?.Reason);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(1)]
	[Trait("Case", "TC-PQ-021")]
	public async Task CiphertextOfAnotherLength_EndsTheExchange(int difference)
	{
		using ScriptedHostKey hostKey = new();
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> client = ConnectClientAsync(near);
		await using ScriptedPeer peer = new(far);
		await StartServerSideAsync(peer, "mlkem768-sha256");

		await peer.SendPacketAsync(Reply(hostKey, new byte[1088 + difference], new byte[32]), Token);

		await AssertKeyExchangeFailedAsync(peer, client);
	}

	[Fact]
	[Trait("Case", "TC-PQ-022")]
	public async Task CiphertextForAnotherKey_FailsTheHostSignature()
	{
		using ScriptedHostKey hostKey = new();
		using MLKem other = MLKem.GenerateKey(MLKemAlgorithm.MLKem768);
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> client = ConnectClientAsync(near);
		await using ScriptedPeer peer = new(far);
		(byte[] init, byte[][] exchanged) = await StartServerSideAsync(peer, "mlkem768-sha256");
		other.Encapsulate(out byte[] ciphertext, out byte[] secret);
		byte[] hash = KexPeer.ExchangeHash("mlkem768-sha256", [.. exchanged, hostKey.Blob, init, ciphertext, secret]);

		await peer.SendPacketAsync(Reply(hostKey, ciphertext, hash), Token);

		await AssertKeyExchangeFailedAsync(peer, client);
	}

	[Fact]
	[Trait("Case", "TC-PQ-023")]
	public async Task Hybrids_StayFirst()
	{
		using SshEcdsaPrivateKey hostKey = TestKeys.Ecdsa();
		string[] offered = [.. Registry.KeyExchanges.Names];

		(SshTransport client, SshTransport server) = await Ends.ConnectAsync(Registry, Registry, hostKey, Token);
		await using SshTransport first = client;
		await using SshTransport second = server;

		int firstPure = Array.FindIndex(offered, static name => name is "mlkem512-sha256" or "mlkem768-sha256" or "mlkem1024-sha384");
		Assert.True(firstPure > 0, "No pure method is offered.");
		string[] hybrids = ["mlkem1024nistp384-sha384", "mlkem768nistp256-sha256"];
		Assert.All(
			hybrids,
			hybrid => Assert.InRange(Array.IndexOf(offered, hybrid), 0, firstPure - 1));
		Assert.Equal("mlkem1024nistp384-sha384", Assert.IsType<SshNegotiatedAlgorithms>(client.Algorithms).KeyExchange);
	}

	[Theory]
	[InlineData("a byte after the key")]
	[InlineData("another message")]
	[Trait("Case", "TC-PQ-049")]
	public async Task InitOfAnotherForm_IsAProtocolError(string fault)
	{
		using SshEcdsaPrivateKey hostKey = TestKeys.Ecdsa();
		using MLKem key = MLKem.GenerateKey(MLKemAlgorithm.MLKem768);
		PeerDataWriter init = new PeerDataWriter()
			.WriteByte(fault == "another message" ? KexPeer.REPLY : KexPeer.INIT)
			.WriteString(key.ExportEncapsulationKey());
		byte[] sent = fault == "a byte after the key" ? [.. init.ToArray(), 0] : init.ToArray();
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions options = new() { Registry = Registry, HostKeys = [hostKey] };
		Task<SshTransport> server = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		await peer.ReadPacketAsync(Token);
		await peer.SendPacketAsync(KexPeer.KexInit(["mlkem768-sha256"]), Token);

		await peer.SendPacketAsync(sent, Token);

		Assert.Equal((uint)SshDisconnectReason.ProtocolError, await peer.ReadDisconnectAsync(Token));
		await Assert.ThrowsAnyAsync<SshException>(() => server);
	}

	[Fact]
	[Trait("Case", "TC-PQ-049")]
	public async Task ReplyWithBytesAfterItsFields_IsAProtocolError()
	{
		using ScriptedHostKey hostKey = new();
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> client = ConnectClientAsync(near);
		await using ScriptedPeer peer = new(far);
		(byte[] init, byte[][] exchanged) = await StartServerSideAsync(peer, "mlkem768-sha256");
		using MLKem theirs = MLKem.ImportEncapsulationKey(MLKemAlgorithm.MLKem768, init);
		theirs.Encapsulate(out byte[] ciphertext, out byte[] secret);
		byte[] hash = KexPeer.ExchangeHash("mlkem768-sha256", [.. exchanged, hostKey.Blob, init, ciphertext, secret]);

		await peer.SendPacketAsync((byte[])[.. Reply(hostKey, ciphertext, hash), 0], Token);

		Assert.Equal((uint)SshDisconnectReason.ProtocolError, await peer.ReadDisconnectAsync(Token));
		await Assert.ThrowsAnyAsync<SshException>(() => client);
	}

	[Fact]
	[Trait("Case", "TC-PQ-048")]
	public async Task PlatformThatLosesSupport_EndsTheExchange()
	{
		SwitchedPlatform platform = new();
		using ServiceProvider provider = Ends.Provider(
			builder => builder.ConfigureAlgorithms(algorithms => algorithms.AddPureMlKem(Ends.OWNER)),
			services => services.AddSingleton<ISshPostQuantumPlatform>(platform));
		using SshEcdsaPrivateKey hostKey = TestKeys.Ecdsa();
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions options = new() { Registry = Ends.Registry(provider), HostKeys = [hostKey] };
		using MLKem key = MLKem.GenerateKey(MLKemAlgorithm.MLKem768);
		platform.Supported = false;
		Task<SshTransport> server = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		await peer.ReadPacketAsync(Token);
		await peer.SendPacketAsync(KexPeer.KexInit(["mlkem768-sha256"]), Token);

		await peer.SendPacketAsync(new PeerDataWriter().WriteByte(KexPeer.INIT).WriteString(key.ExportEncapsulationKey()).ToArray(), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		SshDisconnectedException ended = await Assert.ThrowsAnyAsync<SshDisconnectedException>(() => server);
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, ended.Disconnect?.Reason);
	}

	private static byte[] Reply(ScriptedHostKey hostKey, byte[] ciphertext, byte[] hash) => new PeerDataWriter()
		.WriteByte(KexPeer.REPLY)
		.WriteString(hostKey.Blob)
		.WriteString(ciphertext)
		.WriteString(hostKey.Sign(hash))
		.ToArray();

	private Task<SshTransport> ConnectClientAsync(InMemoryCarrier near) => SshTransport.ConnectAsync(
		near,
		new SshClientTransportOptions { Registry = Registry, HostName = Wire.HOST, HostKeyVerifier = new TrustingVerifier() },
		Token).AsTask();

	/// <summary>Exchanges identification and KEXINIT as the server and reads the client's encapsulation key.</summary>
	/// <returns>The key and the first four fields of the exchange hash: V_C, V_S, I_C and I_S.</returns>
	private async Task<(byte[] Init, byte[][] Exchanged)> StartServerSideAsync(ScriptedPeer peer, string method)
	{
		byte[] theirs = await KexPeer.ReadIdentificationAsync(peer, Token);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		byte[] theirOffer = await peer.ReadPacketAsync(Token);
		byte[] offer = KexPeer.KexInit([method]);
		await peer.SendPacketAsync(offer, Token);
		PeerDataReader request = new(await peer.ReadPacketAsync(Token));
		Assert.Equal(KexPeer.INIT, request.ReadByte());
		byte[] init = request.ReadString().ToArray();

		return (init, [theirs, System.Text.Encoding.ASCII.GetBytes(ScriptedPeer.IDENTIFICATION), theirOffer, offer]);
	}

	private async Task AssertKeyExchangeFailedAsync(ScriptedPeer peer, Task<SshTransport> client)
	{
		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(() => client);
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, ended.Disconnect?.Reason);
	}

	private static async Task IgnoreFailureAsync(Task task) => await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
}
