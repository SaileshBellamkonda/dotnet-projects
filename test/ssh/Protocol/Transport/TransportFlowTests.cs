// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>Reading goes on while writing waits, so that two sides that both write cannot stop each other.</summary>
/// <remarks>Specification: RFC 4253 sections 6, 7.1, 9 and 11.4; RFC 4252 section 5.1.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportFlowTests
{
	private const int KIB = 1024;
	private const int MESSAGES = 200;

	// A message number no layer knows: its receiver answers UNIMPLEMENTED from the flow that reads.
	private const byte UNKNOWN = 192;

	// The peer reads nothing until the transport has delivered what came after the message that needs an answer.
	[Fact]
	[Trait("Case", "TC-TRANSPORT-059")]
	public async Task UnknownMessage_WhileSendingIsStuck_DoesNotStopTheReading()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await AuthenticateServerAsync(session, transport);
		Task sending = StartStuckSendAsync(session, transport);

		// A failure while the send is held up is reported only after the disposal has waited out its own limit for the
		// disconnect, so the duration says nothing and each step has to name itself.
		await StepAsync("the peer sending the unknown message", () => session.SendAsync([UNKNOWN]));
		await StepAsync("the peer sending the request", () => session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]));
		await StepAsync(
			"the request arriving",
			async () => Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number));
		await StepAsync("the peer reading the held data", () => session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA));
		await StepAsync("the peer reading UNIMPLEMENTED", () => session.ExpectUnimplementedAsync());
		await StepAsync("the held send completing", () => sending);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task AuthenticationSuccess_WhileSendingIsStuck_DoesNotStopTheReading()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync();
		Task sending = StartStuckSendAsync(session, transport);

		await session.SendAsync([SshMessageNumbers.USERAUTH_SUCCESS]);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await transport.ReceiveAsync(session.Token)).Number);
		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
		await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
		await sending;
	}

	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task KeyExchange_WhileSendingIsStuck_DoesNotStopTheReading()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await AuthenticateServerAsync(session, transport);
		Task sending = StartStuckSendAsync(session, transport);

		await session.SendAsync(new PeerKexInit().ToPayload());
		await session.SendAsync(PeerSession.ClientMessage());
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
		await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
		await session.ReadKexInitAsync();
		await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		await sending;
	}

	// Both send their first KEXINIT before they read anything, into pipes that hold less than one.
	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task Handshake_OverPipesSmallerThanItsMessages_Completes()
	{
		await using PeerSession session = new();
		session.SutEnd.Outgoing.Capacity = 64;
		session.PeerEnd.Outgoing.Capacity = 64;

		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, PeerSession.ServerOptions(), session.Token).AsTask();
		await using SshTransport client = await SshTransport.ConnectAsync(session.SutEnd, PeerSession.ClientOptions(), session.Token);
		await using SshTransport server = await accepting;

		Assert.False(client.Closed.IsCompleted);
		Assert.False(server.Closed.IsCompleted);
	}

	// Data both ways, messages that are answered with UNIMPLEMENTED and key exchanges, all over small pipes.
	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task BothSides_KeepSendingAndAnswering_UnderLoad()
	{
		await using PeerSession session = new();
		session.SutEnd.Outgoing.Capacity = 4 * KIB;
		session.PeerEnd.Outgoing.Capacity = 4 * KIB;
		SshClientTransportOptions clientOptions = PeerSession.ClientOptions();
		SshServerTransportOptions serverOptions = PeerSession.ServerOptions();

		foreach (SshLimits limits in (SshLimits[])[clientOptions.Limits, serverOptions.Limits])
		{
			limits.ReExchangeDataLimit = 256 * KIB;
			limits.MaximumPeerReExchangesPerMinute = 1000;
		}

		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, serverOptions, session.Token).AsTask();
		await using SshTransport client = await SshTransport.ConnectAsync(session.SutEnd, clientOptions, session.Token);
		await using SshTransport server = await accepting;
		await server.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);
		await client.ReceiveAsync(session.Token);

		await Task.WhenAll(
			SendMixedAsync(client, session.Token),
			SendMixedAsync(server, session.Token),
			ReceiveNumberedAsync(client, session.Token),
			ReceiveNumberedAsync(server, session.Token));

		Assert.False(client.Closed.IsCompleted);
		Assert.False(server.Closed.IsCompleted);
	}

	// The exchange is done for a caller only when this side's NEWKEYS is out too, and a failure to write it is theirs.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-REKEY-025")]
	public async Task RequestedExchange_CompletesOnceOurNewKeysAreWritten(bool writeFails)
	{
		const string MAC = "failing@goldbull.test";
		await using PeerSession session = new() { UsesMac = true };
		RecordingMac mac = new(MAC)
		{
			ComputeFailure = writeFails ? new InvalidOperationException("The MAC failed.") : null,
			ComputeFailsOn = SshMessageNumbers.NEWKEYS,
		};
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Replace(new PlainCipher(TestRegistry.CIPHER) { MacMode = SshCipherMacMode.Separate });
		options.Registry.Macs.Add(mac);
		PeerKexInit init = new() { MacClientToServer = [MAC], MacServerToClient = [MAC] };
		await using SshTransport transport = await session.ConnectServerAsync(options, init);
		Task requested = transport.RequestKeyExchangeAsync(session.Token).AsTask();
		await session.ReadKexInitAsync();

		// Our reply in the exchange is stuck from here on, and with it the NEWKEYS behind it.
		session.SutEnd.Outgoing.Capacity = 16;
		await session.SendAsync(init.ToPayload());
		await session.SendAsync(PeerSession.ClientMessage());
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.SendAsync([SshMessageNumbers.USERAUTH_REQUEST]);
		await transport.ReceiveAsync(session.Token);
		await Task.Delay(200, session.Token);
		Assert.False(requested.IsCompleted);

		await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);

		if (writeFails)
		{
			SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(() => requested);
			Assert.Equal(SshDisconnectReason.MacError, exception.DisconnectReason);

			return;
		}

		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		await requested;
	}

	// A verifier can answer after the connection has ended; what the exchange then still queues must not be kept.
	[Fact]
	[Trait("Case", "TC-REKEY-022")]
	public async Task ExchangeThatOutlivesTheConnection_DisposesTheKeysItMade()
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		LateVerifier verifier = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Registry.Ciphers.Replace(new PlainCipher(TestRegistry.CIPHER) { Log = log });
		options.HostKeyVerifier = verifier;
		await using SshTransport transport = await session.ConnectClientAsync(options);
		verifier.Hold = true;
		await session.ExchangeKexInitAsync();
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		await session.SendAsync(PeerSession.ServerMessage());
		await verifier.Asked.Task.WaitAsync(session.Token);
		await transport.DisconnectAsync(cancellationToken: session.Token);

		verifier.Answer.SetResult();

		while (!log.Disposed.Any(static disposed => disposed.Outbound))
		{
			await Task.Delay(10, session.Token);
		}
	}

	private static async Task AuthenticateServerAsync(PeerSession session, SshTransport transport)
	{
		await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);
		await session.ExpectAsync(SshMessageNumbers.USERAUTH_SUCCESS);
	}

	private static async Task StepAsync(string name, Func<Task> step)
	{
		try
		{
			await step();
		}
		catch (Exception exception)
		{
			throw new InvalidOperationException($"Failed at {name}.", exception);
		}
	}

	private static Task StartStuckSendAsync(PeerSession session, SshTransport transport)
	{
		session.SutEnd.Outgoing.Capacity = KIB;
		Task sending = transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[16 * KIB]), session.Token).AsTask();
		Assert.False(sending.IsCompleted, "The send was not held up by a peer that does not read.");

		return sending;
	}

	private static async Task SendMixedAsync(SshTransport transport, CancellationToken cancellationToken)
	{
		byte[] body = new byte[16 * KIB];

		for (int number = 0; number < MESSAGES; number++)
		{
			BinaryPrimitives.WriteInt32BigEndian(body, number);
			await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, body), cancellationToken);

			if (number % 4 == 0)
			{
				await transport.SendAsync(new SshMessage(UNKNOWN, default), cancellationToken);
			}
		}
	}

	private static async Task ReceiveNumberedAsync(SshTransport transport, CancellationToken cancellationToken)
	{
		for (int number = 0; number < MESSAGES; number++)
		{
			SshMessage message = await transport.ReceiveAsync(cancellationToken);

			Assert.Equal(number, BinaryPrimitives.ReadInt32BigEndian(message.Body.Span));
		}
	}

	// Ignores the token, as a verifier that waits for a person may.
	private sealed class LateVerifier : ISshHostKeyVerifier
	{
		public bool Hold { get; set; }

		public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public TaskCompletionSource Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			if (Hold)
			{
				Asked.TrySetResult();
				await Answer.Task;
			}

			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted };
		}
	}
}
