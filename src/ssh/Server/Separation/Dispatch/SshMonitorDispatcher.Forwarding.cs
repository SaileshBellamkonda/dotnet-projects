// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// Forwarding: the authority judges, connects and listens as in one process, and the monitor carries the bytes between the
// target and the network process. What the network process says of a request is what the client sent, and no more.
// Specification: RFC 4254 sections 7.1 and 7.2.
internal sealed partial class SshMonitorDispatcher
{
	private const int PUMP_BUFFER = 32 * 1024;

	// Set once something may listen, which then has to be closed.
	private bool _listened;

	// The forwarded connections carried now, both kinds together, each until its pump has ended.
	private int _forwarding;

	private bool TryReserveForwarding(SshServerConnection host)
	{
		if (Interlocked.Increment(ref _forwarding) <= host.Settings.Limits.MaximumForwardingChannels)
		{
			return true;
		}

		ReleaseForwarding();

		return false;
	}

	private void ReleaseForwarding() => _ = Interlocked.Decrement(ref _forwarding);

	private async ValueTask ConnectAsync(SshMonitorOpenConnect request, CancellationToken cancellationToken)
	{
		if (_host is not { } host)
		{
			await RefuseAsync(request.Correlation, SshMonitorRefusal.Unsupported, cancellationToken).ConfigureAwait(false);

			return;
		}

		_ = await AnswerBesideAsync(request.Correlation, () => ConnectAsync(host, request, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	private async Task<(SshMonitorMessage Reply, Action? Sent)> ConnectAsync(
		SshServerConnection host,
		SshMonitorOpenConnect request,
		CancellationToken cancellationToken)
	{
		if (!TryReserveForwarding(host))
		{
			return (Refused(SshMonitorRefusal.Shortage), null);
		}

		Held? held = null;

		try
		{
			held = await ConnectHeldAsync(host, request, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			if (held is null)
			{
				ReleaseForwarding();
			}
		}

		if (held is null)
		{
			return (Refused(SshMonitorRefusal.Denied), null);
		}

		host.ChannelOpened(request.ChannelType);
		SshMonitorChannel channel = held.Channel;
		SshAuthorityStreamId stream = held.Stream;

		// After the reply, so that no data comes before the identifier it names is known.
		return (new SshMonitorOpened { Id = channel.Id }, () => Track(CarryConnectAsync(host, request.ChannelType, channel, stream, cancellationToken)));
	}

	// Connects and takes the stream into the table; null when it is not to be carried, and nothing is left open then.
	private async Task<Held?> ConnectHeldAsync(SshServerConnection host, SshMonitorOpenConnect request, CancellationToken cancellationToken)
	{
		SshForwardingOpen open = new(
			new SshForwardingEndpoint(request.Host, request.Port),
			new SshForwardingEndpoint(request.OriginatorAddress, request.OriginatorPort));
		SshAuthorityStreamId stream = await _authority
			.ConnectAsync(_connection, request.ChannelType, open, cancellationToken)
			.ConfigureAwait(false);
		Held? held = null;

		try
		{
			if (await host.Audit.RecordAsync(SshAuditEventTypes.CHANNEL, SshAuditOutcome.Success, target: request.ChannelType, cancellationToken: cancellationToken)
				.ConfigureAwait(false))
			{
				held = AddStream(request.ChannelType, program: null);
			}
		}
		finally
		{
			if (held is null)
			{
				await _authority.CloseAsync(stream).ConfigureAwait(false);
			}
		}

		if (held is not null)
		{
			held.Stream = stream;
		}

		return held;
	}

	private async Task CarryConnectAsync(
		SshServerConnection host,
		string channelType,
		SshMonitorChannel channel,
		SshAuthorityStreamId stream,
		CancellationToken cancellationToken)
	{
		try
		{
			await PumpAsync(channel, stream, cancellationToken).ConfigureAwait(false);
			await channel.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			host.ChannelClosed(channelType);
			ReleaseForwarding();
			// The one close of this stream; a second would be taken for a stream that is not of the connection.
			await _authority.CloseAsync(stream).ConfigureAwait(false);
		}
	}

	private async ValueTask ListenAsync(SshMonitorListen request, CancellationToken cancellationToken)
	{
		if (_host is not { } host)
		{
			await RefuseAsync(request.Correlation, SshMonitorRefusal.Unsupported, cancellationToken).ConfigureAwait(false);

			return;
		}

		_listened = true;
		_ = await AnswerBesideAsync(request.Correlation, () => ListenForAsync(host, request, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	private async Task<(SshMonitorMessage Reply, Action? Sent)> ListenForAsync(
		SshServerConnection host,
		SshMonitorListen request,
		CancellationToken cancellationToken)
	{
		SshForwardingEndpoint requested = new(request.Address, request.Port);

		if (host.Draining)
		{
			await SshAuthorityForwarding.DeniedAsync(host, "listen", requested, cancellationToken).ConfigureAwait(false);

			return (Refused(SshMonitorRefusal.Denied), null);
		}

		SshAuthorityListener? listener = await _authority
			.ListenAsync(_connection, request.ProtocolName, requested, cancellationToken)
			.ConfigureAwait(false);

		if (listener is null)
		{
			return (Refused(SshMonitorRefusal.Denied), null);
		}

		SshMonitorListening listening = new()
		{
			ListenerId = listener.Id,
			Address = listener.Binding.Address,
			Port = (ushort)listener.Binding.Port,
		};

		// Accepting starts after the reply, so that no connection is told of before its listener.
		return (listening, () => _authority.StartAccepting(
			listener,
			(from, stream, closing) => CarryAcceptedAsync(host, listener, from, stream, closing)));
	}

	// The listeners close the stream of the authority once this returns, which for one over the limit is at once.
	private async Task CarryAcceptedAsync(
		SshServerConnection host,
		SshAuthorityListener listener,
		SshForwardingOpen from,
		SshAuthorityStreamId stream,
		CancellationToken cancellationToken)
	{
		// Waited for at the end like the other work. Tracked before the table is looked at, which then takes nothing once
		// the end has begun.
		TaskCompletionSource carried = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Track(carried.Task);

		try
		{
			if (!TryReserveForwarding(host))
			{
				return;
			}

			try
			{
				await CarryStreamAsync(listener, from, stream, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				ReleaseForwarding();
			}
		}
		finally
		{
			carried.SetResult();
		}
	}

	private async Task CarryStreamAsync(
		SshAuthorityListener listener,
		SshForwardingOpen from,
		SshAuthorityStreamId stream,
		CancellationToken cancellationToken)
	{
		if (AddStream(listener.ProtocolName, program: null) is not { } held)
		{
			return;
		}

		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _endingToken);
		SshMonitorChannel channel = held.Channel;
		await SendOfStreamAsync(new SshMonitorIncoming
		{
			ListenerId = listener.Id,
			StreamId = channel.Id,
			ConnectedAddress = from.Target.Address,
			ConnectedPort = (ushort)from.Target.Port,
			OriginatorAddress = from.Originator.Address,
			OriginatorPort = (ushort)from.Originator.Port,
		}).ConfigureAwait(false);
		await PumpAsync(channel, stream, either.Token).ConfigureAwait(false);
		await channel.DisposeAsync().ConfigureAwait(false);
	}

	private async ValueTask CancelListenAsync(SshMonitorCancelListen request, CancellationToken cancellationToken)
	{
		if (_host is null)
		{
			await RefuseAsync(request.Correlation, SshMonitorRefusal.Unsupported, cancellationToken).ConfigureAwait(false);

			return;
		}

		SshForwardingEndpoint binding = new(request.Address, request.Port);
		_ = await AnswerBesideAsync(
			request.Correlation,
			async () => (
				await _authority.CancelListenAsync(request.ProtocolName, binding).ConfigureAwait(false)
					? new SshMonitorDone()
					: Refused(SshMonitorRefusal.Denied),
				null),
			cancellationToken).ConfigureAwait(false);
	}

	// Both directions at once. A channel that is gone ends what goes to the client at once and lets what the client sent
	// drain to the target for a while.
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete", Justification = "Both are awaited before the sources are disposed.")]
	private async Task PumpAsync(SshMonitorChannel channel, SshAuthorityStreamId stream, CancellationToken cancellationToken)
	{
		using CancellationTokenSource up = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		using CancellationTokenSource down = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task both = Task.WhenAll(
			PumpOneAsync(token => ToTargetAsync(channel, stream, token), up, down),
			PumpOneAsync(token => ToClientAsync(channel, stream, token), down, up));

		if (await Task.WhenAny(both, channel.Closed).ConfigureAwait(false) != both)
		{
			await down.CancelAsync().ConfigureAwait(false);
			up.CancelAfter(FarewellTime);
		}

		await both.ConfigureAwait(false);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A side that breaks ends its own forwarding only.")]
	private static async Task PumpOneAsync(Func<CancellationToken, Task> pump, CancellationTokenSource own, CancellationTokenSource other)
	{
		try
		{
			await pump(own.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			await own.CancelAsync().ConfigureAwait(false);
			await other.CancelAsync().ConfigureAwait(false);
		}
	}

	private async Task ToTargetAsync(SshMonitorChannel channel, SshAuthorityStreamId stream, CancellationToken cancellationToken)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(PUMP_BUFFER);

		try
		{
			int read;

			while ((read = await channel.Stream.ReadAsync(buffer.AsMemory(0, PUMP_BUFFER), cancellationToken).ConfigureAwait(false)) > 0)
			{
				await _authority.WriteAsync(stream, buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
				await _authority.FlushAsync(stream, cancellationToken).ConfigureAwait(false);
			}

			await _authority.CompleteWritesAsync(stream, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(buffer);
			ArrayPool<byte>.Shared.Return(buffer);
		}
	}

	private async Task ToClientAsync(SshMonitorChannel channel, SshAuthorityStreamId stream, CancellationToken cancellationToken)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(PUMP_BUFFER);

		try
		{
			int read;

			while ((read = await _authority.ReadAsync(stream, buffer.AsMemory(0, PUMP_BUFFER), cancellationToken).ConfigureAwait(false)) > 0)
			{
				await channel.Stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			}

			await channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(buffer);
			ArrayPool<byte>.Shared.Return(buffer);
		}
	}
}
