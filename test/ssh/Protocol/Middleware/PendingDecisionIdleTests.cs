// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>A connection that holds its idle limit while a decision about it is pending.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PendingDecisionIdleTests
{
	private static readonly TimeSpan Idle = TimeSpan.FromMinutes(1);
	private static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);

	[Fact]
	[Trait("Case", "TC-MWFIX-013")]
	public async Task HeldConnection_IsNotEndedAsIdle()
	{
		ManualTimeProvider time = new();
		await using ConnectionPeer peer = await StartAsync(time);
		using ISshIdleHold pending = peer.Connection.HoldIdle(Longest);

		time.Advance(Idle * 3);

		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-017")]
	public async Task IdleTime_CountsFromAnAllowedDecisionThatOutlastedTheLimit()
	{
		ManualTimeProvider time = new();
		await using ConnectionPeer peer = await StartAsync(time);
		ISshIdleHold first = peer.Connection.HoldIdle(Longest);
		ISshIdleHold second = peer.Connection.HoldIdle(Longest);
		time.Advance(Idle * 2);
		first.Dispose();
		// One that is disposed twice takes back nothing of another.
		first.Dispose();
		time.Advance(Idle * 2);
		await peer.ExpectSilenceAsync();

		second.Allow();
		second.Dispose();
		time.Advance(Idle - TimeSpan.FromTicks(1));
		await peer.ExpectSilenceAsync();
		time.Advance(TimeSpan.FromTicks(1));

		_ = await peer.ExpectDisconnectAsync(SshDisconnectReason.ByApplication);
	}

	[Theory]
	[Trait("Case", "TC-MWFIX-022")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task HoldThatEndsWithoutAllowing_IsNoActivity(bool outlasts)
	{
		ManualTimeProvider time = new();
		await using ConnectionPeer peer = await StartAsync(time);
		time.Advance(Idle / 2);
		ISshIdleHold refused = peer.Connection.HoldIdle(Longest);

		if (outlasts)
		{
			time.Advance(Idle);
		}

		refused.Dispose();
		time.Advance(Idle / 2);

		_ = await peer.ExpectDisconnectAsync(SshDisconnectReason.ByApplication);
	}

	[Theory]
	[Trait("Case", "TC-MWFIX-024")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task HoldsThatFollowOneAnother_EndAtTheBound(bool allowed)
	{
		ManualTimeProvider time = new();
		await using ConnectionPeer peer = await StartAsync(time);
		ISshIdleHold pending = peer.Connection.HoldIdle(Longest);
		TimeSpan passed = TimeSpan.Zero;

		// Each is taken before the one before it ends.
		while (passed + Idle < Idle + Longest)
		{
			time.Advance(Idle);
			passed += Idle;
			ISshIdleHold next = peer.Connection.HoldIdle(Longest);

			if (allowed)
			{
				pending.Allow();
			}

			pending.Dispose();
			pending = next;
			await peer.ExpectSilenceAsync();
		}

		time.Advance(Idle);

		_ = await peer.ExpectDisconnectAsync(SshDisconnectReason.ByApplication);
		pending.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-018")]
	public async Task RunningChannel_WithNothingPending_StillEndsAsIdle()
	{
		ManualTimeProvider time = new();
		await using ConnectionPeer peer = await StartAsync(time);
		(ISshChannel channel, _) = await peer.OpenFromSutAsync(peerChannel: 1);

		time.Advance(Idle);

		_ = await peer.ExpectDisconnectAsync(SshDisconnectReason.ByApplication);
		await channel.Closed.WaitAsync(peer.Token);
	}

	private static Task<ConnectionPeer> StartAsync(ManualTimeProvider time) => ConnectionPeer.StartAsync(options: new SshConnectionOptions
	{
		TimeProvider = time,
		Limits = new() { ConnectionIdleTimeout = Idle },
	});
}
