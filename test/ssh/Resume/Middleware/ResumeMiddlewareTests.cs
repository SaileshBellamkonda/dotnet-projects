// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Resume.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Resume.Middleware;

/// <summary>A resumable session and the middleware of its client.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResumeMiddlewareTests : ResumeTestBase
{
	[Fact]
	[Trait("Case", "TC-MWCLI-012")]
	public async Task RefusedReconnect_EndsTheSessionAfterOneAttempt()
	{
		await StartServerAsync();
		Probe<SshConnectMiddlewareContext> gate = new();
		ISshResumableClient client = Client(builder => builder.AddMiddleware(ResumeServer.OWNER, "gate", gate));
		await using ISshResumableSession session = await client.StartShellAsync(Identity(), cancellationToken: Token);
		gate.Refuses = true;
		Network.Cut();

		SshResumeException ended = await Assert.ThrowsAsync<SshResumeException>(async () => await session.ResumeAsync(Token));

		Assert.Equal(SshResumeFailure.Refused, ended.Failure);
		Assert.IsType<SshClientMiddlewareRefusedException>(ended.InnerException);
		Assert.False(session.CanResume);
		await Assert.ThrowsAsync<SshResumeException>(async () => await session.ResumeAsync(Token));
		await Assert.ThrowsAsync<SshResumeException>(() => session.Completion);
		Assert.Equal(2, gate.Calls.Count);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-019")]
	public async Task CommandOfAResumableSession_IsAskedAsOneOfASession_AndAResumeAsksNoOperation()
	{
		await StartServerAsync();
		Probe<SshClientCommandMiddlewareContext> commands = new();
		Probe<SshOperationMiddlewareContext> operations = new();
		ISshResumableClient client = Client(builder =>
		{
			builder.AddMiddleware(ResumeServer.OWNER, "commands", commands);
			builder.AddMiddleware(ResumeServer.OWNER, "operations", operations);
		});
		await using ISshResumableSession session = await client.StartCommandAsync(Identity(), "uptime", cancellationToken: Token);
		Assert.True(session.CanResume);
		Network.Cut();

		await session.ResumeAsync(Token);

		Assert.Equal("uptime", Assert.Single(commands.Calls).Command);
		Assert.Equal(
			[SshClientOperationKind.ChannelOpen, SshClientOperationKind.Command],
			operations.Calls.Select(static context => context.Kind));
		Assert.All(operations.Calls, static context => Assert.Equal(SshChannelTypes.SESSION, context.ChannelType));
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-019")]
	public async Task RefusedCommandOfAResumableSession_IsNotSent()
	{
		ResumeServer server = await StartServerAsync();
		Probe<SshClientCommandMiddlewareContext> commands = new() { Refuses = true };
		ISshResumableClient client = Client(builder => builder.AddMiddleware(ResumeServer.OWNER, "commands", commands));

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await client.StartCommandAsync(Identity(), "uptime", cancellationToken: Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Empty(server.Programs);
	}

	private ISshResumableClient Client(Action<ISshClientBuilder> configure) =>
		BuildClient(configure: configure).GetRequiredService<ISshResumableClient>();

	private sealed class Probe<TContext> : ISshClientMiddleware<TContext>
		where TContext : SshClientContext
	{
		private readonly ConcurrentQueue<TContext> _calls = new();

		public IReadOnlyList<TContext> Calls => [.. _calls];

		public bool Refuses { get; set; }

		public ValueTask InvokeAsync(TContext context, SshMiddlewareNext<TContext> next, CancellationToken cancellationToken = default)
		{
			_calls.Enqueue(context);

			return Refuses ? ValueTask.CompletedTask : next(context, cancellationToken);
		}
	}
}
