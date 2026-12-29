// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Connection;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// A local or remote TCP forwarding that is in place.
/// </summary>
/// <remarks>
/// <para>
/// It ends when it is disposed or when its connection ends, and either closes its listener. Disposing a remote
/// forwarding sends <c>cancel-tcpip-forward</c> and waits for the answer; until then the server can still open channels
/// for it, and they are accepted. Channels that are open stay open.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The run of the forwarding disposes what it owns.")]
public sealed class SshTcpForwarding : IAsyncDisposable
{
	private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

	// A local forwarding: this side listens.
	internal SshTcpForwarding(ISshConnection connection, ISshForwardingListener listener, SshForwardingEndpoint target)
	{
		Binding = listener.Binding;
		Target = target;
		Closed = RunAsync(connection, listener);
	}

	// A remote forwarding: the server listens, and the connection carries what arrives there.
	internal SshTcpForwarding(ISshRemoteForwarding remote, SshForwardingEndpoint target)
	{
		Binding = remote.Binding;
		Target = target;
		Closed = WatchAsync(remote);
	}

	/// <summary>Gets the place that is listened on.</summary>
	/// <value>
	/// On this side for a local forwarding and on the server for a remote one. It names the port that was taken when
	/// port 0 was asked for.
	/// </value>
	public SshForwardingEndpoint Binding { get; }

	/// <summary>Gets the place that connections are forwarded to.</summary>
	/// <value>Reached by the server for a local forwarding and by this side for a remote one.</value>
	public SshForwardingEndpoint Target { get; }

	/// <summary>Gets a task that completes when the forwarding has ended and its listener is closed.</summary>
	/// <value>It does not fail.</value>
	public Task Closed { get; }

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_asked.TrySetResult();
		await Closed.ConfigureAwait(false);
	}

	private async Task WatchAsync(ISshRemoteForwarding remote)
	{
		await Task.WhenAny(remote.Closed, _asked.Task).ConfigureAwait(false);
		await remote.DisposeAsync().ConfigureAwait(false);
	}

	private async Task RunAsync(ISshConnection connection, ISshForwardingListener listener)
	{
		using CancellationTokenSource stop = new();
		Task accepting = AcceptAsync(connection, listener, stop.Token);
		await Task.WhenAny(accepting, connection.Closed, _asked.Task).ConfigureAwait(false);
		await stop.CancelAsync().ConfigureAwait(false);
		await accepting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await listener.DisposeAsync().ConfigureAwait(false);
	}

	// A connection is carried on its own: it ends with its channel and not with the forwarding.
	private async Task AcceptAsync(ISshConnection connection, ISshForwardingListener listener, CancellationToken cancellationToken)
	{
		while (true)
		{
			ISshForwardedConnection accepted = await listener.AcceptAsync(cancellationToken).ConfigureAwait(false);
			_ = CarryAsync(connection, accepted);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One connection that fails leaves the forwarding in place.")]
	private async Task CarryAsync(ISshConnection connection, ISshForwardedConnection local)
	{
		await using (local.ConfigureAwait(false))
		{
			using Activity? span = SshTcpForwardingTelemetry.StartForward();
			bool forwarded = false;

			try
			{
				SshForwardingOpen open = new(Target, local.Originator ?? default);
				SshTcpForwardingProtocol protocol = new();
				ISshChannel channel = await connection
					.OpenChannelAsync(protocol.DirectChannelType, new SshChannelOptions { Data = protocol.EncodeChannelOpen(open), IsForwarding = true })
					.ConfigureAwait(false);
				SshTcpForwardingTelemetry.CountAttempt(SshTcpForwardingTelemetry.LISTENER, span, failure: null);
				forwarded = true;
				span?.Stop();

				await using (channel.ConfigureAwait(false))
				{
					// The program on this side closes its connection itself, once it has read to the end.
					await SshDuplexRelay.RelayAsync(local, channel, Timeout.InfiniteTimeSpan).ConfigureAwait(false);
				}
			}
			catch (Exception exception) when (!forwarded)
			{
				// Closing the connection is all its program is told.
				SshTcpForwardingTelemetry.CountAttempt(SshTcpForwardingTelemetry.LISTENER, span, exception);
			}
		}
	}
}
