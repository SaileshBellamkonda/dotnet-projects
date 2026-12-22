// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

using GoldBull.Ssh.Server.Policy.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Limits of the first key exchange and of the later ones.</summary>
public sealed partial class TransportLimitTests
{
	[Theory]
	[InlineData(1024 * KIB, 3800, 512, true)]
	[InlineData(1024 * KIB, 0, 1100, false)]
	[InlineData(256 * KIB, 0, 200, true)]
	[InlineData(256 * KIB, 0, 300, false)]
	[InlineData(4 * 1024 * KIB, 0, 2000, true)]
	[Trait("Case", "TC-LIMITS-018")]
	[Trait("Case", "TC-LIMITS-019")]
	[Trait("Case", "TC-DEFENCE-028")]
	public async Task HandshakeMemory_IsBounded(int limit, int offeredNames, int messages, bool completes)
	{
		ChattyKeyExchange server = new(messages, KIB);
		ChattyKeyExchange client = new(messages, KIB);
		await using PolicyServer host = await PolicyServer.StartAsync(Token, builder =>
		{
			Limits(builder, limits => limits.MaximumHandshakeMemory = limit);
			builder.ConfigureAlgorithms(server.Only);
		});

		// Long names after the method that is used make the client's KEXINIT about as large as a packet may be.
		void Offer(ISshBuilder builder) => builder.ConfigureAlgorithms(algorithms =>
		{
			client.Only(algorithms);
			string[] fillers = [.. Enumerable.Range(0, offeredNames).Select(static index => $"filler-{index:D4}-{new string('x', 36)}@tests.invalid")];

			foreach (string name in fillers)
			{
				algorithms.AddKeyExchange(PolicyServer.OWNER, new ChattyKeyExchangeName(name, client));
			}

			algorithms.UpdateAlgorithmOrder(PolicyServer.OWNER, SshAlgorithmCategory.KeyExchange, _ => [client.Name, .. fillers]);
		});

		if (completes)
		{
			await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(host.Listener.Connect(), Token, Offer);
		}
		else
		{
			SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
				await PolicyPeer.HandshakeAsync(host.Listener.Connect(), Token, Offer));
			Assert.Equal(SshDisconnectReason.KeyExchangeFailed, refused.Disconnect?.Reason);
		}
	}

	[Theory]
	[InlineData(0, 30)]
	[InlineData(1, 30)]
	[InlineData(2, 30)]
	[InlineData(2, 60)]
	[Trait("Case", "TC-LIMITS-021")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server ends the carrier.")]
	public async Task ClientThatStalls_IsDroppedAtTheHandshakeTimeout(int stage, int seconds)
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await PolicyServer.StartAsync(
			Token,
			builder => Limits(builder, limits => limits.HandshakeTimeout = TimeSpan.FromSeconds(seconds)),
			time);
		InMemoryCarrier carrier = server.Listener.Connect();
		ScriptedPeer peer = new(carrier);
		await peer.ReadLineAsync(Token);
		await SendStagesAsync(peer, stage);
		Task<string> dropped = Waiting.UntilDroppedAsync(carrier, Token);
		await Task.Delay(100, Token);

		time.Advance(TimeSpan.FromSeconds(seconds - 1));
		await Task.Delay(100, Token);
		Assert.False(dropped.IsCompleted);
		time.Advance(TimeSpan.FromSeconds(1));

		byte[] received = Encoding.Latin1.GetBytes(await dropped);
		(byte Number, uint Reason)? last = LastPacket(received);

		if (stage == 0)
		{
			// Without the client's identification the stream is only closed.
			Assert.NotEqual(SshMessageNumbers.DISCONNECT, last?.Number);
		}
		else
		{
			Assert.Equal((SshMessageNumbers.DISCONNECT, (uint)SshDisconnectReason.KeyExchangeFailed), last);
		}
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-021")]
	public async Task HandshakeThatFinishesAfter29Seconds_StaysConnected()
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await PolicyServer.StartAsync(Token, timeProvider: time);
		InMemoryCarrier carrier = server.Listener.Connect();
		await Task.Delay(100, Token);
		time.Advance(TimeSpan.FromSeconds(29));
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(carrier, Token);

		time.Advance(TimeSpan.FromSeconds(2));

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[Trait("Case", "TC-LIMITS-021")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier under the peer is disposed.")]
	public async Task ServerThatStalls_IsDroppedByTheClient(int stage)
	{
		ManualTimeProvider time = new();
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using InMemoryCarrier owned = server;
		ServiceCollection services = new();
		services.AddSsh();
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshClientTransportOptions options = new()
		{
			Registry = provider.GetRequiredService<ISshRegistry>(),
			HostName = "server.example",
			HostKeyVerifier = new TrustingVerifier(),
			TimeProvider = time,
		};
		Task<SshTransport> connecting = SshTransport.ConnectAsync(client, options, Token).AsTask();
		ScriptedPeer peer = new(server);
		await peer.ReadLineAsync(Token);
		await SendStagesAsync(peer, stage);
		await Task.Delay(100, Token);

		time.Advance(TimeSpan.FromSeconds(29));
		await Task.Delay(100, Token);
		Assert.False(connecting.IsCompleted);
		time.Advance(TimeSpan.FromSeconds(1));

		await Assert.ThrowsAsync<SshDisconnectedException>(() => connecting);
		(byte Number, uint Reason)? last = LastPacket(Encoding.Latin1.GetBytes(await Waiting.UntilDroppedAsync(server, Token)));

		if (stage == 0)
		{
			Assert.NotEqual(SshMessageNumbers.DISCONNECT, last?.Number);
		}
		else
		{
			Assert.Equal((SshMessageNumbers.DISCONNECT, (uint)SshDisconnectReason.KeyExchangeFailed), last);
		}
	}

	[Theory]
	[InlineData(10, 9, 0, 0, false, true)]
	[InlineData(10, 10, 0, 0, false, true)]
	[InlineData(10, 11, 0, 0, false, false)]
	[InlineData(10, 20, 7, 0, false, true)]
	[InlineData(10, 20, 0, 2 * 1024 * KIB, false, true)]
	[InlineData(10, 10, 1, 0, true, true)]
	[InlineData(3, 3, 0, 0, false, true)]
	[InlineData(3, 4, 0, 0, false, false)]
	[InlineData(100, 100, 0, 0, false, true)]
	[InlineData(100, 101, 0, 0, false, false)]
	[Trait("Case", "TC-LIMITS-022")]
	public async Task PeerReExchangesBackToBack_AreLimited(int limit, int count, int secondsApart, int bytesBefore, bool ownRekeys, bool completes)
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await PolicyServer.StartAsync(
			Token,
			builder => Limits(builder, limits =>
			{
				limits.MaximumPeerReExchangesPerMinute = limit;

				// The server's own re-exchanges are mixed in by letting its interval pass between those of the client.
				if (ownRekeys)
				{
					limits.ReExchangeInterval = TimeSpan.FromSeconds(1);
				}
			}),
			time);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		async Task RunAsync()
		{
			for (int index = 0; index < count; index++)
			{
				time.Advance(TimeSpan.FromSeconds(secondsApart));

				for (int sent = 0; sent < bytesBefore; sent += 32 * KIB)
				{
					await SendIgnoreAsync(peer, 32 * KIB);
				}

				await peer.Transport.RequestKeyExchangeAsync(Token);
				Assert.False(await peer.GlobalAsync("made-up@tests.invalid", default, Token));
			}
		}

		if (completes)
		{
			await RunAsync();
		}
		else
		{
			SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(RunAsync);
			Assert.Equal(SshDisconnectReason.KeyExchangeFailed, refused.Disconnect?.Reason);
		}
	}

	// Stage 0 sends nothing, stage 1 the identification and stage 2 a KEXINIT too.
	private async Task SendStagesAsync(ScriptedPeer peer, int stage)
	{
		if (stage >= 1)
		{
			await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		}

		if (stage >= 2)
		{
			PeerDataWriter init = new PeerDataWriter()
				.WriteByte(SshMessageNumbers.KEXINIT)
				.WriteRaw(new byte[16])
				.WriteNameList("ecdh-sha2-nistp256")
				.WriteNameList("ecdsa-sha2-nistp256")
				.WriteNameList("aes128-ctr")
				.WriteNameList("aes128-ctr")
				.WriteNameList("hmac-sha2-256")
				.WriteNameList("hmac-sha2-256")
				.WriteNameList("none")
				.WriteNameList("none")
				.WriteNameList()
				.WriteNameList()
				.WriteBoolean(false)
				.WriteUInt32(0);
			await peer.SendPacketAsync(init.ToArray(), Token);
		}
	}

	// The number and, of a disconnect, the reason of the last clear packet after any identification line.
	private static (byte Number, uint Reason)? LastPacket(byte[] received)
	{
		int offset = received.AsSpan().StartsWith("SSH-"u8) ? Array.IndexOf(received, (byte)'\n') + 1 : 0;
		(byte, uint)? last = null;

		while (offset + 6 <= received.Length)
		{
			int length = (int)BinaryPrimitives.ReadUInt32BigEndian(received.AsSpan(offset));
			byte number = received[offset + 5];
			last = (number, number == SshMessageNumbers.DISCONNECT ? BinaryPrimitives.ReadUInt32BigEndian(received.AsSpan(offset + 6)) : 0);
			offset += 4 + length;
		}

		return last;
	}

	/// <summary>A further name a client offers; it is never chosen.</summary>
	private sealed class ChattyKeyExchangeName(string name, ChattyKeyExchange like) : ISshKeyExchangeAlgorithm
	{
		public string Name => name;

		public ISshHash Hash => like.Hash;

		public SshSharedSecretEncoding SharedSecretEncoding => like.SharedSecretEncoding;

		public SshServerProof ServerProof => like.ServerProof;

		public SshHostKeyCapabilities RequiredHostKeyCapabilities => like.RequiredHostKeyCapabilities;

		public int SecurityStrength => like.SecurityStrength;

		public IReadOnlyList<SshMessageDeclaration> Messages => like.Messages;

		public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
			throw new InvalidOperationException("The name is never chosen.");

		public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default) =>
			throw new InvalidOperationException("The name is never chosen.");
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
