// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Sessions and channels that nothing happens on.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the programs looked at here.")]
public sealed class IdleLimitTests : IDisposable
{
	private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ManualTimeProvider _time = new();

	public IdleLimitTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-POLICY-026")]
	public async Task Connection_WithNothingGoingOn_IsDisconnected()
	{
		await using ServerHost host = await StartAsync(connection: Limit, channel: null);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await RoundTripAsync(client);

		_time.Advance(Limit - TimeSpan.FromSeconds(1));
		await RoundTripAsync(client);
		_time.Advance(TimeSpan.FromSeconds(1));

		await client.Connection.Closed.WaitAsync(Token);
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await RoundTripAsync(client));
		Assert.Equal(SshDisconnectReason.ByApplication, ended.Disconnect?.Reason);
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-026")]
	public async Task Channel_WithNothingGoingOn_IsClosedAndTheConnectionStays()
	{
		await using ServerHost host = await StartAsync(connection: null, channel: Limit);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		ISshChannel channel = await client.StartCommandAsync(TestCommands.WAIT, Token);

		_time.Advance(Limit - TimeSpan.FromSeconds(1));
		await RoundTripAsync(client);
		Assert.False(channel.Closed.IsCompleted);
		_time.Advance(TimeSpan.FromSeconds(1));

		await channel.Closed.WaitAsync(Token);
		Assert.True(host.Commands.Started.TryPeek(out TestCommands.Program? program));
		await program.Disposed.WaitAsync(Token);
		_time.Advance(Limit * 10);
		Assert.Equal("next", await client.RunAsync("next", Token));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-026")]
	public async Task BothLimits_EndTheChannelAndThenTheConnection()
	{
		await using ServerHost host = await StartAsync(connection: Limit, channel: Limit);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		ISshChannel channel = await client.StartCommandAsync(TestCommands.WAIT, Token);

		_time.Advance(Limit);

		// The channel closes in order, which the connection's end would have cut short.
		Assert.Equal(0, await channel.Stream.ReadAsync(new byte[1], Token));
		// A connection ended for the same silence would be gone by now, with the clock standing still.
		await Task.Delay(200, Token);
		await RoundTripAsync(client);
		await Waiting.AdvanceUntilAsync(_time, client.Connection.Closed, TimeSpan.FromSeconds(1), Token);
		Assert.True(_time.GetUtcNow() - DateTimeOffset.UnixEpoch < Limit * 2, "The connection outlived its own limit.");
	}

	[Fact]
	[Trait("Case", "TC-POLICY-026")]
	public async Task WithoutLimits_NothingEnds()
	{
		await using ServerHost host = await StartAsync(connection: null, channel: null);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		ISshChannel channel = await client.StartCommandAsync(TestCommands.WAIT, Token);

		// Short of the hour after which keys are exchanged again, which this clock would give no time to finish.
		_time.Advance(TimeSpan.FromMinutes(59));

		await RoundTripAsync(client);
		Assert.False(channel.Closed.IsCompleted);
	}

	[Theory]
	[InlineData("client data")]
	[InlineData("program output")]
	[InlineData("channel request")]
	[Trait("Case", "TC-POLICY-027")]
	public async Task Activity_OnAChannel_KeepsItAndTheConnection(string activity)
	{
		await using ServerHost host = await StartAsync(connection: Limit, channel: Limit);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		ISshChannel channel = await client.StartCommandAsync(TestCommands.WAIT, Token);
		Assert.True(host.Commands.Started.TryPeek(out TestCommands.Program? program));

		for (int i = 0; i < 5; i++)
		{
			_time.Advance(TimeSpan.FromSeconds(40));

			if (activity == "client data")
			{
				await channel.Stream.WriteAsync("x"u8.ToArray(), Token);
				await program.Session.Channel.Stream.ReadExactlyAsync(new byte[1], Token);
			}
			else if (activity == "program output")
			{
				await program.Session.Channel.Stream.WriteAsync("x"u8.ToArray(), Token);
				Assert.Equal(1, await channel.Stream.ReadAsync(new byte[1], Token));
			}
			else
			{
				await channel.SendRequestAsync(SshSessionRequests.Signal("USR1"), Token);
				await Waiting.UntilAsync(() => program.Signals > i, Token);
			}

			// A separated server takes what was sent to its monitor on its own time, so each case waits above for the
			// program to have it: the clock must not move past the limit before the server saw the activity.
			await RoundTripAsync(client);
		}

		Assert.False(channel.Closed.IsCompleted);
		Assert.False(client.Connection.Closed.IsCompleted);
	}

	[Theory]
	[InlineData("global")]
	[InlineData("channel")]
	[Trait("Case", "TC-POLICY-027")]
	public async Task Keepalives_AreNotActivity(string kind)
	{
		await using ServerHost host = await StartAsync(connection: Limit, channel: Limit);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		ISshChannel channel = await client.StartCommandAsync(TestCommands.WAIT, Token);

		_time.Advance(TimeSpan.FromSeconds(40));
		await (kind == "global"
			? RoundTripAsync(client)
			: channel.SendRequestAsync(new SshRequest("keepalive@tests.invalid", default, WantReply: true), Token).AsTask());
		_time.Advance(TimeSpan.FromSeconds(20));

		await channel.Closed.WaitAsync(Token);
	}

	[Theory]
	[InlineData(0, true)]
	[InlineData(-1, true)]
	[InlineData(0, false)]
	[InlineData(-1, false)]
	[Trait("Case", "TC-POLICY-026")]
	public async Task Start_WithAnIdleLimitThatIsNoTime_Fails(int seconds, bool ofConnection)
	{
		TimeSpan limit = TimeSpan.FromSeconds(seconds);
		await using ServerHost host = new(Limits(ofConnection ? limit : null, ofConnection ? null : limit));

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		string setting = ofConnection ? nameof(SshLimits.ConnectionIdleTimeout) : nameof(SshLimits.ChannelIdleTimeout);
		Assert.Contains(error.Failures, text => text.Contains(setting, StringComparison.Ordinal));
	}

	private static Action<ISshServerBuilder> Limits(TimeSpan? connection, TimeSpan? channel) =>
		builder => builder.ConfigureTransport(transport => transport.UpdateLimits(ServerHost.OWNER, limits =>
		{
			limits.ConnectionIdleTimeout = connection;
			limits.ChannelIdleTimeout = channel;
		}));

	// A global request of a name nobody knows is answered all the same, as a keepalive is.
	private async Task RoundTripAsync(ClientPeer client) =>
		await client.Connection.SendGlobalRequestAsync(new SshRequest("made-up@tests.invalid", default, WantReply: true), Token);

	private Task<ServerHost> StartAsync(TimeSpan? connection, TimeSpan? channel) =>
		ServerHost.StartAsync(Token, Limits(connection, channel), _time);
}
