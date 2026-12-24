// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Limits of the connection protocol: channels, pending requests and buffered data.</summary>
public sealed partial class TransportLimitTests
{
	private const long BUFFERED = 16 * 1024 * KIB;
	private const string HELD = "held@tests.invalid";

	[Theory]
	[InlineData(100)]
	[InlineData(3)]
	[InlineData(150)]
	[Trait("Case", "TC-LIMITS-013")]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task ChannelOverTheLimit_IsRefused(int limit)
	{
		await using Harness harness = await ConnectAsync(limits => limits.MaximumChannels = limit);

		for (int index = 0; index < limit; index++)
		{
			Assert.True((await harness.Channels.OpenAsync()).Confirmed, $"Channel {index + 1}");
		}

		RawOpen refused = await harness.Channels.OpenAsync();
		Assert.False(refused.Confirmed);
		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.Reason);
		await AssertAnsweredAsync(harness.Channels);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-014")]
	public async Task ClosedChannel_FreesItsSlotOnlyOnceBothSidesClosed()
	{
		await using Harness harness = await ConnectAsync();
		List<uint> channels = await OpenAsync(harness.Channels, 100);

		await harness.Channels.CloseAsync(channels[0]);
		await harness.Channels.NextAsync(SshMessageNumbers.CHANNEL_CLOSE);
		Assert.True((await harness.Channels.OpenAsync()).Confirmed);

		// The server closes this channel when the command exits; the client does not answer yet.
		await harness.Channels.ExecAsync(channels[1], "date");
		await harness.Channels.NextAsync(SshMessageNumbers.CHANNEL_CLOSE);
		Assert.False((await harness.Channels.OpenAsync()).Confirmed);

		await harness.Channels.CloseAsync(channels[1]);
		Assert.True((await harness.Channels.OpenAsync()).Confirmed);
	}

	[Theory]
	[InlineData(16)]
	[InlineData(2)]
	[InlineData(20)]
	[Trait("Case", "TC-LIMITS-015")]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task PendingOpenOverTheLimit_IsRefused(int limit)
	{
		await using Harness harness = await ConnectAsync(limits => limits.MaximumPendingChannelOpens = limit, HELD);

		for (int index = 0; index < limit; index++)
		{
			await harness.Channels.SendOpenAsync(HELD);
		}

		RawOpen refused = await harness.Channels.OpenAsync(HELD);

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.Reason);
	}

	[Theory]
	[InlineData(64, 63)]
	[InlineData(64, 64)]
	[InlineData(4, 4)]
	[InlineData(80, 80)]
	[Trait("Case", "TC-LIMITS-016")]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task PendingGlobalRequests_AreHeldAndAnsweredInOrder(int limit, int count)
	{
		HeldRequests held = new();
		await using Harness harness = await ConnectAsync(limits => limits.MaximumPendingGlobalRequests = limit, held: held);

		for (int index = 0; index < count; index++)
		{
			await harness.Channels.GlobalAsync(HELD, wantReply: true, (uint)index);
		}

		// An open is answered although the requests are not, so all of them have arrived.
		Assert.True((await harness.Channels.OpenAsync()).Confirmed);
		held.Release();

		for (int index = 0; index < count; index++)
		{
			SshMessage reply = await harness.Channels.NextAsync(SshMessageNumbers.REQUEST_SUCCESS, SshMessageNumbers.REQUEST_FAILURE);
			Assert.Equal(SshMessageNumbers.REQUEST_SUCCESS, reply.Number);
			Assert.Equal((uint)index, new PeerDataReader(reply.Body).ReadUInt32());
		}
	}

	[Theory]
	[InlineData(64)]
	[InlineData(4)]
	[InlineData(80)]
	[Trait("Case", "TC-LIMITS-016")]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task GlobalRequestOverTheLimit_EndsTheConnection(int limit)
	{
		await using Harness harness = await ConnectAsync(limits => limits.MaximumPendingGlobalRequests = limit, held: new HeldRequests());

		for (int index = 0; index <= limit; index++)
		{
			await harness.Channels.GlobalAsync(HELD, wantReply: true);
		}

		await AssertEndsAsync(harness.Peer, SshDisconnectReason.ProtocolError);
	}

	[Theory]
	[InlineData(BUFFERED, 32)]
	[InlineData(1024 * KIB, 4)]
	[InlineData(32 * 1024 * KIB, 64)]
	[Trait("Case", "TC-LIMITS-017")]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task DataPastAWindow_EndsTheConnectionAndGrantsStayBounded(long limit, int count)
	{
		await using Harness harness = await ConnectAsync(limits => limits.MaximumBufferedBytes = limit);
		List<RawOpen> channels = await OpenWaitingAsync(harness.Channels, count);
		Assert.InRange(harness.Channels.Granted, 1, limit);

		await FillAsync(harness.Channels, channels[0].Channel, channels[0].Window, extended: false);
		await harness.Channels.DataAsync(channels[0].Channel, 1);

		await AssertEndsAsync(harness.Peer, SshDisconnectReason.ProtocolError);
		Assert.InRange(harness.Channels.Granted, 1, limit);
	}

	[Theory]
	[InlineData(nameof(SshLimits.MaximumChannels), 0)]
	[InlineData(nameof(SshLimits.MaximumPendingChannelOpens), -1)]
	[InlineData(nameof(SshLimits.MaximumPendingGlobalRequests), 0)]
	[InlineData(nameof(SshLimits.MaximumBufferedBytes), -1)]
	[InlineData(nameof(SshLimits.MaximumHandshakeMemory), 0)]
	[InlineData(nameof(SshLimits.MaximumPendingChannelRequests), 0)]
	[InlineData(nameof(SshLimits.MaximumPendingRequestBytes), -1)]
	[InlineData(nameof(SshLimits.MaximumQueuedReplies), 0)]
	[InlineData(nameof(SshLimits.MaximumChannelEnvironmentVariables), -1)]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task ZeroOrNegativeLimit_IsRefusedAtConfiguration(string setting, int value)
	{
		await using PolicyServer server = new(builder => Limits(builder, limits => Set(limits, setting, value)));

		await Assert.ThrowsAsync<OptionsValidationException>(() => server.StartServicesAsync(Token));
	}

	private static void Set(SshLimits limits, string setting, int value)
	{
		switch (setting)
		{
			case nameof(SshLimits.MaximumChannels):
				limits.MaximumChannels = value;
				break;
			case nameof(SshLimits.MaximumPendingChannelRequests):
				limits.MaximumPendingChannelRequests = value;
				break;
			case nameof(SshLimits.MaximumPendingRequestBytes):
				limits.MaximumPendingRequestBytes = value;
				break;
			case nameof(SshLimits.MaximumQueuedReplies):
				limits.MaximumQueuedReplies = value;
				break;
			case nameof(SshLimits.MaximumChannelEnvironmentVariables):
				limits.MaximumChannelEnvironmentVariables = value;
				break;
			case nameof(SshLimits.MaximumPendingChannelOpens):
				limits.MaximumPendingChannelOpens = value;
				break;
			case nameof(SshLimits.MaximumPendingGlobalRequests):
				limits.MaximumPendingGlobalRequests = value;
				break;
			case nameof(SshLimits.MaximumBufferedBytes):
				limits.MaximumBufferedBytes = value;
				break;
			default:
				limits.MaximumHandshakeMemory = value;
				break;
		}
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-020")]
	public async Task FullBudgetsOfOneConnection_DoNotAffectAnother()
	{
		HeldRequests held = new();
		await using Harness first = await ConnectAsync(held: held);
		await OpenWaitingAsync(first.Channels, 100);

		for (int index = 0; index < 64; index++)
		{
			await first.Channels.GlobalAsync(HELD, wantReply: true);
		}

		await using PolicyPeer second = await PolicyPeer.AuthenticatedAsync(first.Server.Listener.Connect(), Token);
		RawChannels channels = new(second.Transport, Token);
		RawOpen open = await channels.OpenAsync();
		Assert.True(open.Confirmed);
		await channels.ExecAsync(open.Channel, "date", wantReply: true);
		await channels.NextAsync(SshMessageNumbers.CHANNEL_SUCCESS);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-024")]
	public async Task HalfClosedChannel_KeepsItsSlot()
	{
		await using Harness harness = await ConnectAsync();
		List<uint> channels = await OpenAsync(harness.Channels, 100);
		await harness.Channels.ExecAsync(channels[0], "date");
		await harness.Channels.NextAsync(SshMessageNumbers.CHANNEL_CLOSE);

		RawOpen refused = await harness.Channels.OpenAsync();

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.Reason);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-025")]
	public async Task PendingOpens_AreCountedOverAllChannelTypes()
	{
		const string OTHER = "held-too@tests.invalid";
		await using Harness harness = await ConnectAsync(handledTypes: [HELD, OTHER]);

		for (int index = 0; index < 16; index++)
		{
			await harness.Channels.SendOpenAsync(index % 2 == 0 ? HELD : OTHER);
		}

		RawOpen refused = await harness.Channels.OpenAsync(OTHER);

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.Reason);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-026")]
	public async Task GlobalRequestsWithoutReply_AreBoundedToo()
	{
		await using Harness harness = await ConnectAsync(held: new HeldRequests());

		for (int index = 0; index < 64; index++)
		{
			await harness.Channels.GlobalAsync(HELD, wantReply: false);
		}

		Assert.True((await harness.Channels.OpenAsync()).Confirmed);
		await harness.Channels.GlobalAsync(HELD, wantReply: false);

		await AssertEndsAsync(harness.Peer, SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-027")]
	public async Task DataOnAllChannels_StaysWithinTheBuffer()
	{
		await using Harness harness = await ConnectAsync();
		List<RawOpen> channels = await OpenWaitingAsync(harness.Channels, 100);

		long discarded = 0;

		foreach (RawOpen channel in channels)
		{
			discarded += await FillAsync(harness.Channels, channel.Channel, channel.Window, extended: true);
		}

		await AssertAnsweredAsync(harness.Channels);

		// Nobody takes extended data of a client, so it is dropped and its window granted again.
		Assert.InRange(harness.Channels.Granted - discarded, 1, BUFFERED);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns and disposes them.")]
	private async Task<Harness> ConnectAsync(
		Action<SshLimits>? limits = null,
		string? handled = null,
		string[]? handledTypes = null,
		HeldRequests? held = null)
	{
		SpyPolicy allow = new(SshAuthorizationDecision.Allow);
		PolicyServer server = await StartOpenAsync(builder =>
		{
			builder.AddAuthorizationPolicy(PolicyServer.OWNER, "allow", allow);

			if (limits is not null)
			{
				Limits(builder, limits);
			}

			builder.ConfigureChannels(channels =>
			{
				foreach (string type in handledTypes ?? (handled is null ? [] : [handled]))
				{
					channels.AddChannelHandler(PolicyServer.OWNER, new HeldOpens(type));
				}

				if (held is not null)
				{
					channels.AddGlobalRequestHandler(PolicyServer.OWNER, held);
				}
			});
		});
		PolicyPeer peer = await PolicyPeer.AuthenticatedAsync(server.Listener.Connect(), Token);

		return new Harness(server, peer, new RawChannels(peer.Transport, Token));
	}

	private static async Task<List<uint>> OpenAsync(RawChannels channels, int count)
	{
		List<uint> open = [];

		for (int index = 0; index < count; index++)
		{
			RawOpen answer = await channels.OpenAsync();
			Assert.True(answer.Confirmed);
			open.Add(answer.Channel);
		}

		return open;
	}

	// Each channel runs a command that reads nothing, so whatever arrives stays unread.
	private static async Task<List<RawOpen>> OpenWaitingAsync(RawChannels channels, int count)
	{
		List<RawOpen> open = [];

		for (int index = 0; index < count; index++)
		{
			RawOpen answer = await channels.OpenAsync();
			Assert.True(answer.Confirmed);
			await channels.ExecAsync(answer.Channel, RecordedCommands.WAIT, wantReply: true);
			await channels.NextAsync(SshMessageNumbers.CHANNEL_SUCCESS);
			open.Add(answer);
		}

		return open;
	}

	private static async Task<long> FillAsync(RawChannels channels, uint channel, uint window, bool extended)
	{
		long asExtended = 0;

		for (uint sent = 0, chunk = 0; sent < window; sent += chunk)
		{
			chunk = Math.Min(RawChannels.PACKET, window - sent);

			if (extended && sent / RawChannels.PACKET % 2 == 1)
			{
				await channels.ExtendedDataAsync(channel, (int)chunk);
				asExtended += chunk;
			}
			else
			{
				await channels.DataAsync(channel, (int)chunk);
			}
		}

		return asExtended;
	}

	// A request of a type nobody handles is refused at once, which shows that the connection is still there.
	private static async Task AssertAnsweredAsync(RawChannels channels)
	{
		await channels.GlobalAsync("made-up@tests.invalid", wantReply: true);
		await channels.NextAsync(SshMessageNumbers.REQUEST_FAILURE);
	}

	private sealed record Harness(PolicyServer Server, PolicyPeer Peer, RawChannels Channels) : IAsyncDisposable
	{
		public async ValueTask DisposeAsync()
		{
			await Peer.DisposeAsync();
			await Server.DisposeAsync();
		}
	}

	/// <summary>Never answers an open.</summary>
	private sealed class HeldOpens(string type) : ISshChannelHandler
	{
		public string ChannelType => type;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
	}

	/// <summary>Holds every request until released, then answers each with the data it came with.</summary>
	private sealed class HeldRequests : ISshGlobalRequestHandler
	{
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public string RequestName => HELD;

		public void Release() => _released.TrySetResult();

		public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
		{
			await _released.Task.WaitAsync(cancellationToken);

			return new SshRequestReply(Succeeded: true, request.Data);
		}
	}
}
