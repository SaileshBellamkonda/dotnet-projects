// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Idle limits and policies that do not answer.</summary>
public sealed partial class CommandPolicyTests
{
	[Fact]
	[Trait("Case", "TC-POLICY-026")]
	public async Task IdleShell_EndsOnlyWhereALimitIsSet()
	{
		ManualTimeProvider time = new();
		await using PolicyServer limited = await StartIdleAsync(time, TimeSpan.FromSeconds(60));
		await using PolicyServer unlimited = await StartIdleAsync(time, limit: null);
		await using PolicyPeer first = await PolicyPeer.LoginAsync(limited.Listener.Connect(), Token);
		await using PolicyPeer second = await PolicyPeer.LoginAsync(unlimited.Listener.Connect(), Token);
		(ISshChannel idle, bool started) = await first.SessionAsync(SshSessionRequests.Shell(), Token);
		(ISshChannel kept, bool alsoStarted) = await second.SessionAsync(SshSessionRequests.Shell(), Token);
		Assert.True(started && alsoStarted);

		// To the limit and no further: the connection, silent for as long, is left a moment on the server's clock for the
		// channel's close to go out, and a clock that is moved past that moment can end it first.
		time.Advance(TimeSpan.FromSeconds(60));

		Assert.Equal(0, await idle.Stream.ReadAsync(new byte[1], Token));
		Assert.False(first.Connection.Closed.IsCompleted);
		await Waiting.AdvanceUntilAsync(time, first.Connection.Closed, TimeSpan.FromSeconds(61), Token);
		await kept.SendRequestAsync(SshSessionRequests.WindowChange(new SshTerminalSize(80, 24)), Token);
		Assert.False(second.Connection.Closed.IsCompleted);
		Assert.True((await second.SessionAsync(SshSessionRequests.Command("date"), Token)).Accepted);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-027")]
	public async Task ChannelData_ResetsTheIdleLimitAndKeepalivesDoNot()
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await StartIdleAsync(time, TimeSpan.FromSeconds(60));
		await using PolicyPeer busy = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		await using PolicyPeer alive = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		(ISshChannel channel, _) = await busy.SessionAsync(SshSessionRequests.Shell(), Token);
		await alive.SessionAsync(SshSessionRequests.Shell(), Token);

		for (int second = 10; second <= 70; second += 10)
		{
			time.Advance(TimeSpan.FromSeconds(10));

			if (second % 50 == 0)
			{
				await channel.Stream.WriteAsync("x"u8.ToArray(), Token);
			}

			if (!alive.Connection.Closed.IsCompleted && second < 60)
			{
				// A request of a type that is not known is still answered, as keepalives are.
				Assert.False(await alive.GlobalAsync("keepalive@tests.invalid", default, Token));
			}

			// A round trip on the busy connection lets its data arrive before the clock moves on.
			Assert.False(await busy.GlobalAsync("made-up@tests.invalid", default, Token));
		}

		await Waiting.UntilAsync(() => alive.Connection.Closed.IsCompleted, Token);
		Assert.False(busy.Connection.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-028")]
	public async Task PolicyThatNeverAnswers_IsCancelledWithTheConnection()
	{
		StalledPolicy stalled = new();
		await using PolicyServer server = await PolicyServer.StartAsync(Token, builder =>
		{
			builder.AddAuthorizationPolicy(PolicyServer.OWNER, "login", new LoginAndSubsystem());
			builder.AddAuthorizationPolicy(PolicyServer.OWNER, "stalled", stalled);
		});
		PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		ISshChannel channel = await peer.Connection.OpenChannelAsync("session", cancellationToken: Token);
		ValueTask<bool> reply = channel.SendRequestAsync(SshSessionRequests.Command("date"), Token);
		await stalled.Asked.Task.WaitAsync(Token);

		await peer.DisposeAsync();

		await stalled.Cancelled.Task.WaitAsync(Token);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await reply);
		Assert.Empty(server.Commands.Started);
	}

	private Task<PolicyServer> StartIdleAsync(ManualTimeProvider time, TimeSpan? limit) =>
		PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions(),
			builder => builder.ConfigureTransport(transport => transport.UpdateLimits(PolicyServer.OWNER, limits =>
			{
				limits.ChannelIdleTimeout = limit;
				limits.ConnectionIdleTimeout = limit;
			})),
			time);

	/// <summary>Answers no command request until its token is cancelled.</summary>
	private sealed class StalledPolicy : ISshAuthorizationPolicy
	{
		public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
		{
			if (request.RequestName != "exec")
			{
				return SshAuthorizationDecision.Abstain;
			}

			Asked.TrySetResult();

			try
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			}
			catch (OperationCanceledException)
			{
				Cancelled.TrySetResult();

				throw;
			}

			return SshAuthorizationDecision.Allow;
		}
	}
}
