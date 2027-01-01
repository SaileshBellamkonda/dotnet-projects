// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

// Forwarding: the monitor judges, connects and listens, and this carries the bytes between it and the client's channel.
// Specification: RFC 4254 sections 7.1 and 7.2.
internal sealed partial class SshRemoteAuthority : IAsyncDisposable
{
	private readonly ConcurrentBag<Task> _accepting = [];
	private readonly ConcurrentDictionary<uint, SshAuthorityListener> _bound = new();

	/// <inheritdoc />
	public IAsyncDisposable Listeners => this;

	/// <inheritdoc />
	public async ValueTask<SshAuthorityStreamId> ConnectAsync(
		ISshConnection connection,
		string channelType,
		SshForwardingOpen open,
		CancellationToken cancellationToken = default)
	{
		SshMonitorOpenConnect asked = new()
		{
			ChannelType = channelType,
			Host = open.Target.Address,
			Port = (ushort)open.Target.Port,
			OriginatorAddress = open.Originator.Address,
			OriginatorPort = (ushort)open.Originator.Port,
		};

		SshMonitorMessage reply = await AskDecisionAsync(asked, cancellationToken).ConfigureAwait(false);

		return reply is SshMonitorOpened opened
			? new SshAuthorityStreamId(opened.Id)
			: throw new SshChannelOpenException("The forwarding was refused.")
			{
				FailureReason = reply is SshMonitorRefused refused
					? refused.Reason switch
					{
						SshMonitorRefusal.Denied => SshChannelOpenFailureReason.AdministrativelyProhibited,
						SshMonitorRefusal.Shortage => SshChannelOpenFailureReason.ResourceShortage,
						_ => SshChannelOpenFailureReason.ConnectFailed,
					}
					: SshChannelOpenFailureReason.ConnectFailed,
			};
	}

	/// <inheritdoc />
	public async ValueTask<SshAuthorityListener?> ListenAsync(
		ISshConnection connection,
		string protocolName,
		SshForwardingEndpoint requested,
		CancellationToken cancellationToken = default)
	{
		SshMonitorListen asked = new() { ProtocolName = protocolName, Address = requested.Address, Port = (ushort)requested.Port };

		if (await AskDecisionAsync(asked, cancellationToken).ConfigureAwait(false) is not SshMonitorListening listening)
		{
			return null;
		}

		SshAuthorityListener listener = new(listening.ListenerId, protocolName, new SshForwardingEndpoint(listening.Address, listening.Port));
		_bound[listener.Id] = listener;

		return listener;
	}

	/// <inheritdoc />
	public void StartAccepting(SshAuthorityListener listener, Func<SshForwardingOpen, SshAuthorityStreamId, CancellationToken, Task> carry)
	{
		ArgumentNullException.ThrowIfNull(listener);
		ArgumentNullException.ThrowIfNull(carry);

		if (_listeners.TryGetValue(listener.Id, out Channel<SshMonitorIncoming>? incoming))
		{
			_accepting.Add(AcceptAsync(incoming.Reader, carry));
		}
	}

	/// <inheritdoc />
	public async ValueTask<bool> CancelListenAsync(string protocolName, SshForwardingEndpoint binding)
	{
		SshMonitorCancelListen asked = new() { ProtocolName = protocolName, Address = binding.Address, Port = (ushort)binding.Port };

		if (await AskAsync(asked, _closingToken).ConfigureAwait(false) is not SshMonitorDone)
		{
			return false;
		}

		foreach (SshAuthorityListener listener in _bound.Values.Where(listener => listener.ProtocolName == protocolName && listener.Binding == binding))
		{
			if (_bound.TryRemove(listener.Id, out _) && _listeners.TryGetValue(listener.Id, out Channel<SshMonitorIncoming>? incoming))
			{
				_ = incoming.Writer.TryComplete();
			}
		}

		return true;
	}

	/// <inheritdoc />
	public ValueTask<int> ReadAsync(SshAuthorityStreamId stream, Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		ReadStreamAsync(Stream(stream), buffer, cancellationToken);

	/// <inheritdoc />
	public ValueTask WriteAsync(SshAuthorityStreamId stream, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		Stream(stream).WriteAsync(data, cancellationToken);

	/// <inheritdoc />
	public ValueTask FlushAsync(SshAuthorityStreamId stream, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	/// <inheritdoc />
	public ValueTask CompleteWritesAsync(SshAuthorityStreamId stream, CancellationToken cancellationToken = default) =>
		Stream(stream).CompleteWritesAsync(cancellationToken);

	/// <inheritdoc />
	public ValueTask CloseAsync(SshAuthorityStreamId stream) => CloseStreamAsync(stream.Value);

	/// <summary>Takes no further incoming connection and waits for those that are carried.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes once they have ended.</returns>
	async ValueTask IAsyncDisposable.DisposeAsync()
	{
		Dispose();

		foreach (Channel<SshMonitorIncoming> incoming in _listeners.Values)
		{
			_ = incoming.Writer.TryComplete();
		}

		await Task.WhenAll(_accepting).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	private static async ValueTask<int> ReadStreamAsync(SshRemoteStream stream, Memory<byte> buffer, CancellationToken cancellationToken) =>
		(await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)).Count;

	private SshRemoteStream Stream(SshAuthorityStreamId stream) =>
		_streams.TryGetValue(stream.Value, out SshRemoteStream? held) ? held : throw new InvalidOperationException("No such stream.");

	private async Task AcceptAsync(
		ChannelReader<SshMonitorIncoming> incoming,
		Func<SshForwardingOpen, SshAuthorityStreamId, CancellationToken, Task> carry)
	{
		List<Task> carried = [];

		await foreach (SshMonitorIncoming next in incoming.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
		{
			_ = carried.RemoveAll(static task => task.IsCompleted);
			carried.Add(CarryAsync(next, carry));
		}

		await Task.WhenAll(carried).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One connection that fails ends alone.")]
	private async Task CarryAsync(SshMonitorIncoming incoming, Func<SshForwardingOpen, SshAuthorityStreamId, CancellationToken, Task> carry)
	{
		await Task.Yield();

		try
		{
			SshForwardingOpen open = new(
				new SshForwardingEndpoint(incoming.ConnectedAddress, incoming.ConnectedPort),
				new SshForwardingEndpoint(incoming.OriginatorAddress, incoming.OriginatorPort));
			await carry(open, new SshAuthorityStreamId(incoming.StreamId), _closingToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The client refused the channel or the connection ends.
		}
		finally
		{
			await CloseStreamAsync(incoming.StreamId).ConfigureAwait(false);
		}
	}
}
