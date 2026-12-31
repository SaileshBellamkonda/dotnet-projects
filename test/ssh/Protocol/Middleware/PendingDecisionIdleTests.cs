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
	private static readonly TimeSpan _idle = TimeSpan.FromMinutes(1);
	private static readonly TimeSpan _longest = TimeSpan.FromMinutes(10);

	[Fact]
	[Trait("Case", "TC-MWFIX-013")]
	public async Task HeldConnection_IsNotEndedAsIdle()
	{
		ManualTimeProvider time = new();
		await using ConnectionPeer peer = await StartAsync(time, TestContext.Current.CancellationToken);
		using ISshIdleHold pending = peer.Connection.HoldIdle(_longest);

		time.Advance(_idle * 3);

		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-017")]
	public async Task IdleTime_CountsFromAnAllowedDecisionThatOutlastedTheLimit()
	{
		ManualTimeProvider time = new();
		await using ConnectionPeer peer = await StartAsync(time, TestContext.Current.CancellationToken);
		ISshIdleHold first = peer.Connection.HoldIdle(_longest);
		ISshIdleHold second = peer.Connection.HoldIdle(_longest);
		time.Advance(_idle * 2);
		first.Dispose();
		// One that is disposed twice takes back nothing of another.
		first.Dispose();
		time.Advance(_idle * 2);
		await peer.ExpectSilenceAsync();

		second.Allow();
		second.Dispose();
		time.Advance(_idle - TimeSpan.FromTicks(1));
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
		await using ConnectionPeer peer = await StartAsync(time, TestContext.Current.CancellationToken);
		time.Advance(_idle / 2);
		ISshIdleHold refused = peer.Connection.HoldIdle(_longest);

		if (outlasts)
		{
			time.Advance(_idle);
		}

		refused.Dispose();
		time.Advance(_idle / 2);

		_ = await peer.ExpectDisconnectAsync(SshDisconnectReason.ByApplication);
	}

	[Theory]
	[Trait("Case", "TC-MWFIX-024")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task HoldsThatFollowOneAnother_EndAtTheBound(bool allowed)
	{
		ManualTimeProvider time = new();
		await using ConnectionPeer peer = await StartAsync(time, TestContext.Current.CancellationToken);
		ISshIdleHold pending = peer.Connection.HoldIdle(_longest);
		TimeSpan passed = TimeSpan.Zero;

		// Each is taken before the one before it ends.
		while (passed + _idle < _idle + _longest)
		{
			time.Advance(_idle);
			passed += _idle;
			ISshIdleHold next = peer.Connection.HoldIdle(_longest);

			if (allowed)
			{
				pending.Allow();
			}

			pending.Dispose();
			pending = next;
			await peer.ExpectSilenceAsync();
		}

		time.Advance(_idle);

		_ = await peer.ExpectDisconnectAsync(SshDisconnectReason.ByApplication);
		pending.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-018")]
	public async Task RunningChannel_WithNothingPending_StillEndsAsIdle()
	{
		ManualTimeProvider time = new();
		await using ConnectionPeer peer = await StartAsync(time, TestContext.Current.CancellationToken);
		(ISshChannel channel, _) = await peer.OpenFromSutAsync(peerChannel: 1);

		time.Advance(_idle);

		_ = await peer.ExpectDisconnectAsync(SshDisconnectReason.ByApplication);
		await channel.Closed.WaitAsync(peer.Token);
	}

	private static Task<ConnectionPeer> StartAsync(ManualTimeProvider time, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		return ConnectionPeer.StartAsync(options: new SshConnectionOptions
		{
			TimeProvider = time,
			Limits = new() { ConnectionIdleTimeout = _idle },
		});
	}
}
