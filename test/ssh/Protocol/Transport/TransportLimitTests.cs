// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.TestKit.Time;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>The bounds and times a transport holds its peer to (RFC 4253 sections 6, 7 and 11).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportLimitTests
{
	private const int KIB = 1024;

	[Theory]
	[InlineData(false, 16, true)]
	[InlineData(false, 17, false)]
	[InlineData(true, 16, true)]
	[InlineData(true, 17, false)]
	[Trait("Case", "TC-LIMITS-007")]
	public async Task IgnoreAndDebug_BeforeAuthentication_AreCounted(bool sutIsServer, int count, bool accepted)
	{
		await using PeerSession session = new();
		await using SshTransport transport = sutIsServer ? await session.ConnectServerAsync() : await session.ConnectClientAsync();
		await SendIgnoredAsync(session, count);

		if (accepted)
		{
			await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
			Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);

			return;
		}

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-LIMITS-007")]
	public async Task IgnoreAndDebug_AfterAuthentication_AreNotCounted(bool sutIsServer)
	{
		await using PeerSession session = new();
		await using SshTransport transport = sutIsServer ? await session.ConnectServerAsync() : await session.ConnectClientAsync();
		await AuthenticateAsync(session, transport, sutIsServer);

		await SendIgnoredAsync(session, 40);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-008")]
	public async Task IgnoreTraffic_CountsTowardARekey()
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Limits.ReExchangeDataLimit = 64 * KIB;
		await using SshTransport transport = await session.ConnectServerAsync(options);
		await AuthenticateAsync(session, transport, sutIsServer: true);

		for (int packet = 0; packet < 3; packet++)
		{
			await session.SendAsync(SshTransportMessages.Ignore(new byte[32 * KIB]));
		}

		await session.ReadKexInitAsync();
	}

	[Theory]
	[InlineData(20, 20, 0, true)]
	[InlineData(40, 40, 0, false)]
	[InlineData(70, 0, 0, false)]
	[InlineData(30, 0, 1000, false)]
	[Trait("Case", "TC-LIMITS-018")]
	public async Task HandshakeMemory_IsBounded(int first, int second, int offeredNames, bool completes)
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.KeyExchanges.Replace(new ToyKeyExchange(TestRegistry.KEY_EXCHANGE, rounds: 2));
		options.Limits.MaximumHandshakeMemory = 64 * KIB;
		Task<SshTransport> transport = session.StartServer(options);
		await session.ExchangeIdentificationAsync();
		IEnumerable<string> fillers = Enumerable.Range(0, offeredNames).Select(static index => $"filler-{index:D4}-{new string('x', 28)}@tests.invalid");
		await session.ExchangeKexInitAsync(PeerKexInit.With([.. fillers]));

		await session.SendAsync(Exchange(ToyKeyExchange.CLIENT_MESSAGE, first * KIB));

		if (first * KIB < options.Limits.MaximumHandshakeMemory && offeredNames == 0)
		{
			await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);
			await session.SendAsync(Exchange(ToyKeyExchange.CLIENT_MESSAGE + 2, second * KIB));
		}

		if (completes)
		{
			await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE + 2);
			await session.SendAsync([SshMessageNumbers.NEWKEYS]);
			await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
			await using SshTransport connected = await transport;

			return;
		}

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => transport);
	}

	// Stage 0 sends nothing, stage 1 the identification and stage 2 a KEXINIT too.
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[Trait("Case", "TC-LIMITS-021")]
	public async Task Handshake_ThatStalls_EndsAfterThirtySeconds(int stage)
	{
		await using PeerSession session = new();
		ManualTimeProvider clock = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.TimeProvider = clock;
		Task<SshTransport> transport = session.StartServer(options);
		await session.ReadIdentificationAsync();

		if (stage >= 1)
		{
			await session.Peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, session.Token);
			await session.ReadKexInitAsync();
		}

		if (stage >= 2)
		{
			await session.SendAsync(new PeerKexInit().ToPayload());
		}

		clock.Advance(TimeSpan.FromSeconds(29));
		await Task.Delay(100, session.Token);
		Assert.False(transport.IsCompleted);

		clock.Advance(TimeSpan.FromSeconds(1));
		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(() => transport);

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, exception.DisconnectReason);

		// Before the identification exchange is complete there is no packet protocol to say it in.
		if (stage == 0)
		{
			Assert.Empty(await session.Peer.ReadToEndAsync(session.Token));
		}
		else
		{
			await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		}
	}

	[Theory]
	[InlineData(0xffffffffu)]
	[InlineData(0x7ffffff0u)]
	[InlineData(262144u + 4)]
	[Trait("Case", "TC-LIMITS-002")]
	public async Task LengthOverTheMaximum_BeforeKeys_IsAProtocolError(uint length)
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.ReadKexInitAsync();
		byte[] start = new byte[16];
		BinaryPrimitives.WriteUInt32BigEndian(start, length);

		await session.Peer.SendBytesAsync(start, session.Token);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => transport);
	}

	[Theory]
	[InlineData(34999, false)]
	[InlineData(35000, true)]
	[Trait("Case", "TC-LIMITS-003")]
	public void PacketMaximum_HasALowestValue(int maximum, bool accepted)
	{
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Limits.MaximumPacketLength = maximum;

		AssertValidates(options, accepted);
	}

	[Theory]
	[InlineData(nameof(SshLimits.MaximumIdentificationLines), -1)]
	[InlineData(nameof(SshLimits.MaximumIdentificationLineLength), 0)]
	[InlineData(nameof(SshLimits.MaximumIgnoredMessagesBeforeAuthentication), -1)]
	[InlineData(nameof(SshLimits.MaximumHandshakeMemory), 0)]
	[InlineData(nameof(SshLimits.MaximumHandshakeMemory), -1)]
	[InlineData(nameof(SshLimits.MaximumPeerReExchangesPerMinute), -1)]
	[InlineData(nameof(SshLimits.MaximumQueuedBytes), 0)]
	[InlineData(nameof(SshLimits.ReExchangeDataLimit), 0)]
	[InlineData(nameof(SshLimits.ReExchangeInterval), 0)]
	[InlineData(nameof(SshLimits.HandshakeTimeout), 0)]
	[InlineData(nameof(SshLimits.ReExchangeTimeout), -2)]
	[InlineData(nameof(SshLimits.ReExchangeInterval), int.MaxValue)]
	[Trait("Case", "TC-LIMITS-019")]
	public void LimitThatCannotBeUsed_IsRefused(string limit, int value)
	{
		SshServerTransportOptions options = PeerSession.ServerOptions();
		System.Reflection.PropertyInfo property = typeof(SshLimits).GetProperty(limit)!;

		// A time is given in days, so that the largest number is out of every timer's reach.
		object converted = property.PropertyType == typeof(TimeSpan) ? (value == -2 ? TimeSpan.FromSeconds(value) : TimeSpan.FromDays(Math.Min(value, 100)))
			: Convert.ChangeType(value, property.PropertyType, System.Globalization.CultureInfo.InvariantCulture);
		property.SetValue(options.Limits, converted);

		AssertValidates(options, accepted: false);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-019")]
	public void TimesWithoutABound_AreAccepted()
	{
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Limits.HandshakeTimeout = Timeout.InfiniteTimeSpan;
		options.Limits.ReExchangeInterval = Timeout.InfiniteTimeSpan;
		options.Limits.ReExchangeTimeout = Timeout.InfiniteTimeSpan;

		AssertValidates(options, accepted: true);
	}

	private static void AssertValidates(SshTransportOptions options, bool accepted)
	{
		if (accepted)
		{
			options.Validate();
		}
		else
		{
			Assert.Throws<ArgumentException>(options.Validate);
		}
	}

	private static byte[] Exchange(int message, int length) =>
		new PeerDataWriter().WriteByte((byte)message).WriteString(new byte[length]).ToArray();

	private static async Task SendIgnoredAsync(PeerSession session, int count)
	{
		for (int index = 0; index < count; index++)
		{
			await session.SendAsync(index % 2 == 0 ? SshTransportMessages.Ignore([1]) : SshTransportMessages.Debug(false, "debug"));
		}
	}

	private static async Task AuthenticateAsync(PeerSession session, SshTransport transport, bool sutIsServer)
	{
		if (sutIsServer)
		{
			await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);
			await session.ExpectAsync(SshMessageNumbers.USERAUTH_SUCCESS);
		}
		else
		{
			await session.SendAsync([SshMessageNumbers.USERAUTH_SUCCESS]);
			await transport.ReceiveAsync(session.Token);
		}
	}
}
