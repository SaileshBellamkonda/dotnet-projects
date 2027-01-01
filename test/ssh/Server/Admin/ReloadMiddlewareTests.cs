// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Admin.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>Middleware and the administration of a running server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReloadMiddlewareTests : AdminTestBase
{
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "It holds nothing to release.")]
	private readonly Warnings _warnings = new();

	[Fact]
	[Trait("Case", "TC-MWREQ-039")]
	public async Task Reload_ThatDropsAMiddleware_WarnsNamingIt()
	{
		bool reloaded = false;
		await using AdminHost host = await AdminHost.StartAsync(Token, new AdminSettings
		{
			Extra = server =>
			{
				_ = server.Services.AddLogging(logging => logging.AddProvider(_warnings));
				_ = server.AddMiddleware(AdminHost.OWNER, "kept", new Gate());

				if (!reloaded)
				{
					_ = server.AddMiddleware(AdminHost.OWNER, "dropped", new Gate());
				}
			},
		});
		reloaded = true;

		await host.Administration.ReloadAsync(Ops, Token);

		string warning = Assert.Single(_warnings.Middleware);
		Assert.Contains(AdminHost.OWNER + "/dropped", warning, StringComparison.Ordinal);
		Assert.DoesNotContain("kept", warning, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-040")]
	public async Task Reload_ThatKeepsTheMiddleware_DoesNotWarn()
	{
		Gate kept = new();
		await using AdminHost host = await AdminHost.StartAsync(Token, new AdminSettings
		{
			Extra = server =>
			{
				_ = server.Services.AddLogging(logging => logging.AddProvider(_warnings));
				_ = server.AddMiddleware(AdminHost.OWNER, "kept", kept);
			},
		});

		await host.Administration.ReloadAsync(Ops, Token);

		Assert.Empty(_warnings.Middleware);
		ISshConnection connection = await host.ConnectAsync("alice", Token);
		Assert.True(await AdminHost.ExecAsync(connection, Token));
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-034")]
	public async Task Terminate_CancelsAWaitingMiddleware()
	{
		Gate gate = new() { Holds = true };
		await using AdminHost host = await AdminHost.StartAsync(Token, new AdminSettings
		{
			Extra = server => server.AddMiddleware(AdminHost.OWNER, "held", gate),
		});
		ISshConnection connection = await host.ConnectAsync("alice", Token);
		string id = Assert.Single(host.Connections.List()).ConnectionId;
		Task<ISshChannel> open = connection.OpenChannelAsync("session", cancellationToken: Token).AsTask();
		await gate.Asked.Task.WaitAsync(Token);

		Assert.True(await host.Administration.TerminateAsync(Ops, id, cancellationToken: Token));

		await gate.Cancelled.Task.WaitAsync(Token);
		_ = await Assert.ThrowsAnyAsync<Exception>(() => open);
		await connection.Closed.WaitAsync(Token);
	}

	// Lets every channel open and login pass, or holds the channel opens until the token ends.
	private sealed class Gate : ISshServerMiddleware<SshRequestMiddlewareContext>
	{
		public bool Holds { get; init; }

		public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async ValueTask InvokeAsync(
			SshRequestMiddlewareContext context,
			SshMiddlewareNext<SshRequestMiddlewareContext> next,
			CancellationToken cancellationToken = default)
		{
			if (!Holds || context.Name != "session")
			{
				await next(context, cancellationToken).ConfigureAwait(false);

				return;
			}

			await using CancellationTokenRegistration registration = cancellationToken.Register(() => Cancelled.TrySetResult());
			Asked.SetResult();
			await Cancelled.Task.ConfigureAwait(false);
		}
	}

	private sealed class Warnings : ILoggerProvider, ILogger
	{
		private const int MIDDLEWARE_DROPPED = 18229;

		public ConcurrentQueue<string> Middleware { get; } = new();

		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (eventId.Id == MIDDLEWARE_DROPPED && logLevel == LogLevel.Warning)
			{
				Middleware.Enqueue(formatter(state, exception));
			}
		}

		public void Dispose()
		{
		}
	}
}
