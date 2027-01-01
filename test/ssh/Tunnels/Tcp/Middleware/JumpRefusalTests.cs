// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp.Middleware;

/// <summary>The connect middleware of a client on a route through jump hosts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JumpRefusalTests : IDisposable
{
	private const string FIRST = "jump.example";
	private const string SECOND = "inner.example";
	private const string TARGET = "target.example";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Gate _gate = new();

	public JumpRefusalTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWCLI-008")]
	public async Task EachConnectionOfARoute_IsAskedAboutWithItsHop()
	{
		await using PeerHost target = new(TARGET);
		await using PeerHost second = new(SECOND);
		await using PeerHost first = new(FIRST);
		first.ChannelHandlers.Add(new RelayHandler(_ => second.Connector));
		second.ChannelHandlers.Add(new RelayHandler(_ => target.Connector));
		await using ForwardingClient client = Client(first);
		_ = first.AcceptAsync(Token);
		_ = second.AcceptAsync(Token);
		_ = target.AcceptAsync(Token);

		await using ISshConnection connection = await client.Client.ConnectThroughAsync(
			[ForwardingClient.Identity(FIRST), ForwardingClient.Identity(SECOND)], ForwardingClient.Identity(TARGET), cancellationToken: Token);

		Assert.Equal(
			[(FIRST, 0), (SECOND, 1), (TARGET, 2)],
			_gate.Calls.Select(static context => (context.Identity!.HostName, context.Hop)));
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-009")]
	public async Task RefusedSecondHop_DisposesTheFirst()
	{
		await using PeerHost target = new(TARGET);
		await using PeerHost first = new(FIRST);
		first.ChannelHandlers.Add(new RelayHandler(_ => target.Connector));
		await using ForwardingClient client = Client(first);
		_gate.RefusedHop = 1;
		Task<SshConnection> serving = first.AcceptAsync(Token);

		SshJumpException failed = await Assert.ThrowsAsync<SshJumpException>(() => client.Client.ConnectThroughAsync(
			[ForwardingClient.Identity(FIRST)], ForwardingClient.Identity(TARGET), cancellationToken: Token).AsTask());

		Assert.Equal(2, failed.Hop);
		Assert.IsType<SshClientMiddlewareRefusedException>(failed.InnerException);
		await (await serving).Closed.WaitAsync(Token);
	}

	private ForwardingClient Client(PeerHost first) =>
		new(new HostConnector(first), configure: builder => builder.AddMiddleware(ForwardingClient.OWNER, "gate", _gate));

	private sealed class Gate : ISshClientMiddleware<SshConnectMiddlewareContext>
	{
		private readonly ConcurrentQueue<SshConnectMiddlewareContext> _calls = new();

		public IReadOnlyList<SshConnectMiddlewareContext> Calls => [.. _calls];

		public int? RefusedHop { get; set; }

		public ValueTask InvokeAsync(
			SshConnectMiddlewareContext context,
			SshMiddlewareNext<SshConnectMiddlewareContext> next,
			CancellationToken cancellationToken = default)
		{
			_calls.Enqueue(context);

			return context.Hop == RefusedHop ? ValueTask.CompletedTask : next(context, cancellationToken);
		}
	}
}
