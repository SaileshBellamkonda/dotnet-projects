// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>What a middleware that does not finish is given, and what it keeps meanwhile.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MiddlewareTimeLimitTests : IDisposable
{
	private const string HELD = "held@tests.invalid";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Probe<SshRequestMiddlewareContext> _probe = new();
	private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public MiddlewareTimeLimitTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWREQ-030")]
	public async Task ByDefault_ARequestIsRefusedAfterThirtySeconds()
	{
		await using PinnedServer server = await StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		Hang(static context => context.Name == "exec");

		Task<bool> reply = session.SendRequestAsync(SshSessionRequests.Command("date"), Token).AsTask();
		await _asked.Task.WaitAsync(Token);
		server.Time.Advance(TimeSpan.FromSeconds(29));
		Assert.False(_cancelled.Task.IsCompleted);
		server.Time.Advance(TimeSpan.FromSeconds(1));

		Assert.False(await reply);
		await _cancelled.Task.WaitAsync(Token);
		_ = Assert.Single(server.Trail.Refusals());
		Assert.Empty(server.Handlers.Started);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-031")]
	public async Task AConfiguredLimit_RefusesAnOpenAndFreesItsPlace()
	{
		await using PinnedServer server = await StartAsync(builder =>
		{
			_ = builder.Services.Configure<SshServerOptions>(static options => options.MiddlewareTimeLimit = TimeSpan.FromSeconds(5));
			_ = builder.ConfigureTransport(static transport => transport.UpdateLimits(ServerHost.OWNER, static limits => limits.MaximumChannels = 1));
		}, cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		Hang(static _ => true);

		Task<ISshChannel> open = client.Connection.OpenChannelAsync("session", cancellationToken: Token).AsTask();
		await _asked.Task.WaitAsync(Token);
		server.Time.Advance(TimeSpan.FromSeconds(5));

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(() => open);
		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		_probe.Behaves = null;
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-032")]
	public async Task AHeldGlobalRequest_IsAnsweredBeforeTheKeepaliveBehindIt()
	{
		await using PinnedServer server = await StartAsync(
			builder => builder.Services.AddSingleton<ISshGlobalRequestHandler>(new Granting()), cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		Hang(static context => context.Name == HELD);

		Task<SshRequestReply> held = client.Connection.SendGlobalRequestAsync(new SshRequest(HELD, default, WantReply: true), Token).AsTask();
		await _asked.Task.WaitAsync(Token);
		Task<SshRequestReply> keepalive = client.Connection
			.SendGlobalRequestAsync(new SshRequest("keepalive@openssh.com", default, WantReply: true), Token)
			.AsTask();
		Assert.False(held.IsCompleted);
		Assert.False(keepalive.IsCompleted);
		server.Time.Advance(TimeSpan.FromSeconds(30));

		Assert.False((await held).Succeeded);
		Assert.False((await keepalive).Succeeded);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-033")]
	public async Task AWaitingMiddleware_IsNotIdle()
	{
		await using PinnedServer server = await StartAsync(builder =>
		{
			_ = builder.Services.Configure<SshServerOptions>(static options => options.MiddlewareTimeLimit = TimeSpan.FromMinutes(4));
			_ = builder.ConfigureTransport(static transport => transport.UpdateLimits(ServerHost.OWNER, static limits => limits.ConnectionIdleTimeout = TimeSpan.FromMinutes(1)));
		}, cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		_probe.Behaves = async (context, next, token) =>
		{
			_ = _asked.TrySetResult();
			await _release.Task.WaitAsync(token).ConfigureAwait(false);
			await next(context, token).ConfigureAwait(false);
		};

		Task<ISshChannel> open = client.Connection.OpenChannelAsync("session", cancellationToken: Token).AsTask();
		await _asked.Task.WaitAsync(Token);
		server.Time.Advance(TimeSpan.FromMinutes(2));
		_release.SetResult();

		await using ISshChannel session = await open;
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));
	}

	private void Hang(Func<SshRequestMiddlewareContext, bool> hangs) => _probe.Behaves = async (context, next, token) =>
	{
		if (!hangs(context))
		{
			await next(context, token).ConfigureAwait(false);

			return;
		}

		await using CancellationTokenRegistration registration = token.Register(() => _cancelled.TrySetResult());
		_ = _asked.TrySetResult();
		await _cancelled.Task.ConfigureAwait(false);
	};

	private Task<PinnedServer> StartAsync(Action<ISshServerBuilder>? configure = null, CancellationToken cancellationToken = default) => PinnedServer.StartAsync(
		builder =>
		{
			builder.AddProbe(_probe);
			configure?.Invoke(builder);
		},
		cancellationToken: cancellationToken);

	private sealed class Granting : ISshGlobalRequestHandler
	{
		public string RequestName => HELD;

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
	}
}
