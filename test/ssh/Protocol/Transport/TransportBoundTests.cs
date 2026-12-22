// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Time;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>What a transport holds itself and its peer to beyond the single limits.</summary>
/// <remarks>Specification: RFC 4251 sections 9.2 and 9.3; RFC 4253 sections 4.2, 6.1, 9 and 11; RFC 4254 section 5.2.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportBoundTests
{
	private const int KIB = 1024;

	// Below 80 and unused: answered with UNIMPLEMENTED on both sides, before authentication too.
	private const byte UNKNOWN = 9;

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-LIMITS-022")]
	public async Task RekeysAfterMuchData_AreLimitedOnlyBeforeAuthentication(bool authenticated)
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Limits.MaximumPeerReExchangesPerMinute = 2;
		await using SshTransport transport = await session.ConnectServerAsync(options);

		if (authenticated)
		{
			await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);
			await session.ExpectAsync(SshMessageNumbers.USERAUTH_SUCCESS);
		}

		byte[] data = new byte[200 * KIB];
		data[0] = authenticated ? SshMessageNumbers.GLOBAL_REQUEST : SshMessageNumbers.USERAUTH_REQUEST;

		for (int exchange = 0; exchange < 3; exchange++)
		{
			for (int packet = 0; packet < 6; packet++)
			{
				await session.SendAsync(data);
				await transport.ReceiveAsync(session.Token);
			}

			if (exchange == 2 && !authenticated)
			{
				break;
			}

			await session.RekeyAsync(sutIsServer: true);
		}

		if (authenticated)
		{
			Assert.False(transport.Closed.IsCompleted);

			return;
		}

		await session.SendAsync(new PeerKexInit().ToPayload());
		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
	}

	[Theory]
	[InlineData(true, 16, true)]
	[InlineData(true, 17, false)]
	[InlineData(false, 16, true)]
	[InlineData(false, 17, false)]
	[Trait("Case", "TC-LIMITS-007")]
	public async Task UnknownMessages_BeforeAuthentication_AreCounted(bool sutIsServer, int count, bool accepted)
	{
		await using PeerSession session = new();
		await using SshTransport transport = sutIsServer ? await session.ConnectServerAsync() : await session.ConnectClientAsync();

		for (int index = 0; index < count; index++)
		{
			await session.SendAsync([UNKNOWN]);
		}

		for (int index = 0; index < Math.Min(count, 16); index++)
		{
			await session.ExpectUnimplementedAsync();
		}

		if (accepted)
		{
			await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

			// A server takes no connection message before authentication, so the client is the one to show it lives on.
			if (!sutIsServer)
			{
				await transport.ReceiveAsync(session.Token);
				Assert.False(transport.Closed.IsCompleted);
			}

			return;
		}

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	// The maximum less the length, the padding length, the most padding and a tag of 64 bytes.
	[Theory]
	[InlineData(34676, true)]
	[InlineData(34677, false)]
	[Trait("Case", "TC-CONN-017")]
	public async Task PayloadLargerThanAPacketCanCarry_IsNotSent(int length, bool accepted)
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Limits.MaximumPacketLength = 35000;
		await using SshTransport transport = await session.ConnectServerAsync(options);
		SshMessage message = new(SshMessageNumbers.CHANNEL_DATA, new byte[length - 1]);

		if (accepted)
		{
			await transport.SendAsync(message, session.Token);
			Assert.Equal(length, (await session.ReadAsync()).Length);

			return;
		}

		await Assert.ThrowsAsync<ArgumentException>(async () => await transport.SendAsync(message, session.Token));
		await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, default), session.Token);
		await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
	}

	[Theory]
	[InlineData(2, true)]
	[InlineData(3, false)]
	[Trait("Case", "TC-TRANSPORT-029")]
	public async Task LinesBeforeTheIdentification_AreBoundedInAll(int lines, bool accepted)
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Limits.MaximumHandshakeMemory = 16 * KIB;
		Task<SshTransport> transport = session.StartClient(options);
		await session.ReadIdentificationAsync();
		byte[] line = Encoding.ASCII.GetBytes(new string('b', 6000) + "\r\n");
		byte[] sent = [.. Enumerable.Repeat(line, lines).SelectMany(static bytes => bytes), .. "SSH-2.0-Peer_1.0\r\n"u8];

		await session.Peer.SendBytesAsync(sent, session.Token);

		if (accepted)
		{
			await session.ReadKexInitAsync();

			return;
		}

		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(() => transport);
		Assert.Equal(SshDisconnectReason.ProtocolError, exception.DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-005")]
	public void PeerText_HasNothingThatHidesOrReordersIt()
	{
		const string TEXT = "a\u2028b\u2029c\u202Ed\u200Be\\f\U000E0001g\u00ADh\ti";

		Assert.Equal(@"a\u2028b\u2029c\u202ed\u200be\\f\U000e0001g\u00adh\u0009i", SshPeerText.ForLog(TEXT));
		Assert.Equal("a\\u2028b\\u2029c\\u202ed\\u200be\\\\f\\U000e0001g\\u00adh\ti", SshPeerText.ForTerminal(TEXT));
		Assert.Equal("é \U0001F600", SshPeerText.ForLog("é \U0001F600"));
	}

	// A carriage return alone lets what follows it overwrite the line on a terminal.
	[Fact]
	[Trait("Case", "TC-SRVTEL-005")]
	public void PeerText_ForATerminal_KeepsItsLineBreaks_AndEscapesALoneCarriageReturn() =>
		Assert.Equal("one\ntwo\nthree\\u000dfour\\u000d", SshPeerText.ForTerminal("one\r\ntwo\nthree\rfour\r"));

	// A deadline that fires late, after its exchange has finished, must not end the exchange that follows.
	[Fact]
	[Trait("Case", "TC-REKEY-022")]
	public async Task DeadlineOfAnEarlierExchange_DoesNotEndTheRunningOne()
	{
		await using PeerSession session = new();
		KeptTimers clock = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.TimeProvider = clock;
		await using SshTransport transport = await session.ConnectServerAsync(options);
		await session.RekeyAsync(sutIsServer: true);
		await session.ExchangeKexInitAsync();

		// The transport makes the interval timer and then the deadline timer.
		clock.Fire(1);

		await session.RunMethodAsync(sutIsServer: true);
		await session.SendAsync([SshMessageNumbers.USERAUTH_REQUEST]);
		await transport.ReceiveAsync(session.Token);
		Assert.False(transport.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-053")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The transport owns the carrier and disposes it.")]
	public async Task CarrierThatFailsToClose_StillClosesTheTransport()
	{
		await using PeerSession session = new();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, PeerSession.ServerOptions(), session.Token).AsTask();
		await using SshTransport client = await SshTransport.ConnectAsync(new FailingClose(session.SutEnd), PeerSession.ClientOptions(), session.Token);
		await using SshTransport server = await accepting;

		await client.DisconnectAsync(cancellationToken: session.Token);

		await client.Closed.WaitAsync(session.Token);
		await client.DisconnectAsync(cancellationToken: session.Token);
	}

	private sealed class KeptTimers : TimeProvider
	{
		private readonly ManualTimeProvider _clock = new();
		private readonly ConcurrentQueue<(TimerCallback Callback, object? State)> _timers = new();

		public override long TimestampFrequency => _clock.TimestampFrequency;

		public override long GetTimestamp() => _clock.GetTimestamp();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			_timers.Enqueue((callback, state));

			return _clock.CreateTimer(callback, state, dueTime, period);
		}

		public void Fire(int index)
		{
			(TimerCallback callback, object? state) = _timers.ElementAt(index);
			callback(state);
		}
	}

	private sealed class FailingClose(InMemoryCarrier carrier) : ISshCarrier
	{
		public Stream Stream => carrier.Stream;

		public EndPoint? RemoteEndPoint => carrier.RemoteEndPoint;

		public EndPoint? LocalEndPoint => carrier.LocalEndPoint;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => carrier.CompleteWritesAsync(cancellationToken);

		public async ValueTask DisposeAsync()
		{
			await carrier.DisposeAsync();

			throw new InvalidOperationException("The carrier failed to close.");
		}
	}
}
