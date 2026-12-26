// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// What one server connection listens on for its client. Each connection made there is opened to the client as a channel.
/// </summary>
/// <remarks>
/// <para>
/// A request is judged by the restrictions of the key and then by the forwarding policies before anything listens. A name
/// is resolved once, before the policies, and the address they saw is what is listened on. A connection has a bounded number of listeners, only it can cancel them, and they are closed when it ends.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2; RFC 4819 section 4.1.
/// </para>
/// </remarks>
internal sealed class SshServerForwardingListeners(SshServerConnection server) : IAsyncDisposable
{
	private readonly Lock _gate = new();
	private readonly List<Entry> _entries = [];
	private readonly CancellationTokenSource _closing = new();
	private int _starting;
	private bool _closed;

	/// <summary>Adds the listen and cancel requests of the forwarding protocols that no other handler takes.</summary>
	public IReadOnlyList<ISshGlobalRequestHandler> Handlers(IEnumerable<ISshGlobalRequestHandler> others)
	{
		List<ISshGlobalRequestHandler> handlers = [.. others];

		foreach ((ISshForwardingProtocol protocol, ISshForwardingListenerFactory factory) in server.Settings.ForwardingListeners)
		{
			Add(new Asked(protocol.ListenRequestName, (connection, data, cancellationToken) => ListenAsync(connection, protocol, factory, data, cancellationToken)));
			Add(new Asked(protocol.CancelRequestName, (_, data, _) => CancelAsync(protocol, data)));
		}

		return handlers;

		void Add(ISshGlobalRequestHandler handler)
		{
			if (!handlers.Exists(other => other.RequestName == handler.RequestName))
			{
				handlers.Add(handler);
			}
		}
	}

	public async ValueTask DisposeAsync()
	{
		Entry[] entries;

		lock (_gate)
		{
			if (_closed)
			{
				return;
			}

			_closed = true;
			entries = [.. _entries];
			_entries.Clear();
		}

		await CancelAsync(_closing).ConfigureAwait(false);

		foreach (Entry entry in entries)
		{
			await CloseAsync(entry).ConfigureAwait(false);

			// The connection took the listener with it; the trail says so, and nothing waits for that.
			_ = await SshServerForwardingChannel.RecordAsync(server, SshAuditOutcome.Success, "close", entry.Binding, CancellationToken.None)
				.ConfigureAwait(false);
		}

		_closing.Dispose();
	}

	private async ValueTask<SshRequestReply> ListenAsync(
		ISshConnection connection,
		ISshForwardingProtocol protocol,
		ISshForwardingListenerFactory factory,
		ReadOnlyMemory<byte> data,
		CancellationToken cancellationToken)
	{
		SshForwardingEndpoint requested = protocol.DecodeBinding(data.Span);

		// No name of the client is looked up where nothing could allow what it asks.
		if (!SshKeyRestrictions.PermitsListenOn(server.User.KeyOptions, requested.Address, requested.Port) || !server.Settings.MayAllowForwarding)
		{
			await SshServerForwardingChannel.DeniedAsync(server, "listen", requested, cancellationToken).ConfigureAwait(false);

			return Refused;
		}

		// RFC 4254 section 7.1: the empty address is every address, and localhost the loopback ones, of every family.
		bool anyAddress = requested.Address.Length == 0;
		bool loopback = string.Equals(requested.Address, "localhost", StringComparison.OrdinalIgnoreCase);
		IPAddress? address = anyAddress ? IPAddress.Any
			: loopback ? IPAddress.Loopback
			: await SshServerForwardingChannel.ResolveAsync(server, requested.Address, cancellationToken).ConfigureAwait(false);

		SshForwardingContext context = new()
		{
			Connection = connection,
			Operation = SshForwardingOperation.Listen,
			ProtocolName = protocol.Name,
			Endpoint = requested,
			ResolvedAddress = address,
		};

		// A name that did not resolve was judged without an address, and listening on it would resolve it again.
		if (!await SshServerForwardingChannel.AllowsAsync(server, context, cancellationToken).ConfigureAwait(false)
			|| address is null
			|| !Reserve(protocol.Name, requested))
		{
			return Refused;
		}

		if (!await SshServerForwardingChannel.RecordAsync(server, SshAuditOutcome.Success, "listen", requested, cancellationToken)
			.ConfigureAwait(false))
		{
			// The place is given back.
			_ = Keep(entry: null);

			return Refused;
		}

		Entry? entry = null;
		bool kept = false;

		try
		{
			SshForwardingEndpoint judged = anyAddress || loopback ? requested : requested with { Address = address.ToString() };
			ISshForwardingListener listener = await factory.ListenAsync(judged, cancellationToken).ConfigureAwait(false);
			entry = new Entry(protocol, requested with { Port = listener.Binding.Port }, listener);
		}
		catch (Exception failure)
		{
			SshServerLog.ListeningFailed(server.Settings.Logger, server.Id, SshServerTelemetry.ErrorType(failure));

			throw;
		}
		finally
		{
			// The place is taken by the entry or given back.
			kept = Keep(entry);
		}

		// The connection ended meanwhile.
		if (!kept)
		{
			await CloseAsync(entry).ConfigureAwait(false);

			return Refused;
		}

		ReadOnlyMemory<byte> reply = protocol.EncodeListenReply(requested, entry.Binding);
		entry.Accepting = AcceptAsync(connection, entry);
		SshServerLog.ForwardingListening(server.Settings.Logger, server.Id, protocol.Name);

		return new SshRequestReply(true, reply);
	}

	private async ValueTask<SshRequestReply> CancelAsync(ISshForwardingProtocol protocol, ReadOnlyMemory<byte> data)
	{
		SshForwardingEndpoint binding = protocol.DecodeBinding(data.Span);
		Entry? entry;

		lock (_gate)
		{
			entry = _entries.Find(item => item.Protocol.Name == protocol.Name && item.Binding == binding);

			if (entry is not null)
			{
				_ = _entries.Remove(entry);
			}
		}

		if (entry is null)
		{
			return Refused;
		}

		await CloseAsync(entry).ConfigureAwait(false);

		return new SshRequestReply(true, default);
	}

	private static SshRequestReply Refused => new(false, default);

	private bool Reserve(string protocolName, SshForwardingEndpoint requested)
	{
		lock (_gate)
		{
			if (_closed
				|| _entries.Count + _starting >= server.Settings.Limits.MaximumForwardingListeners
				|| (requested.Port != 0 && _entries.Exists(item => item.Protocol.Name == protocolName && item.Binding == requested)))
			{
				return false;
			}

			_starting++;

			return true;
		}
	}

	// Gives back a reserved place, and lists the listener that took it. One that came too late is left to the caller.
	private bool Keep(Entry? entry)
	{
		lock (_gate)
		{
			_starting--;

			if (entry is null || _closed)
			{
				return false;
			}

			_entries.Add(entry);

			return true;
		}
	}

	// What a listener of a consumer registered on a token runs when it is cancelled, and may throw.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What fails here keeps nothing else open.")]
	private async Task CancelAsync(CancellationTokenSource source)
	{
		try
		{
			await source.CancelAsync().ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			SshServerLog.CloseFailed(server.Settings.Logger, SshServerTelemetry.ErrorType(failure));
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener of a consumer that fails to close is left.")]
	private async Task CloseAsync(Entry entry)
	{
		await CancelAsync(entry.Stopped).ConfigureAwait(false);

		try
		{
			await entry.Listener.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			SshServerLog.CloseFailed(server.Settings.Logger, SshServerTelemetry.ErrorType(failure));
		}

		if (entry.Accepting is not null)
		{
			await entry.Accepting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener that fails ends its own forwarding only.")]
	private async Task AcceptAsync(ISshConnection connection, Entry entry)
	{
		CancellationToken stopped = entry.Stopped.Token;

		try
		{
			while (!stopped.IsCancellationRequested)
			{
				ISshForwardedConnection accepted = await entry.Listener.AcceptAsync(stopped).ConfigureAwait(false);
				_ = CarryAsync(connection, entry, accepted);
			}
		}
		// What a cancelled forwarding throws is left to whoever cancelled it.
		catch (Exception failure) when (!stopped.IsCancellationRequested)
		{
			SshServerLog.ListeningFailed(server.Settings.Logger, server.Id, SshServerTelemetry.ErrorType(failure));
		}
	}

	// A connection that the client does not take, or that no channel is free for, is closed. What is carried goes on when
	// the forwarding is cancelled, and ends with the connection.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One connection that fails leaves the forwarding in place.")]
	private async Task CarryAsync(ISshConnection connection, Entry entry, ISshForwardedConnection accepted)
	{
		using IDisposable working = server.Work.Enter();

		await using (accepted.ConfigureAwait(false))
		{
			try
			{
				// Read before anything is awaited: the source is disposed when the connection has ended.
				CancellationToken closing = _closing.Token;
				SshForwardingOpen open = new(entry.Binding, accepted.Originator ?? new SshForwardingEndpoint(string.Empty, 0));

				if (!await SshServerForwardingChannel.RecordAsync(server, SshAuditOutcome.Success, "accept", entry.Binding, closing)
					.ConfigureAwait(false))
				{
					return;
				}

				ISshChannel channel = await connection
					.OpenChannelAsync(
						entry.Protocol.ForwardedChannelType,
						new SshChannelOptions { Data = entry.Protocol.EncodeChannelOpen(open), IsForwarding = true },
						closing)
					.ConfigureAwait(false);

				await using (channel.ConfigureAwait(false))
				{
					await SshDuplexRelay
						.RelayAsync(channel, accepted, Timeout.InfiniteTimeSpan, server.Settings.TimeProvider, closing)
						.ConfigureAwait(false);
				}
			}
			catch (Exception failure)
			{
				// The client refused, or a side broke. The connection is closed, which is all there is to do.
				SshServerLog.ForwardedConnectionEnded(server.Settings.Logger, server.Id, SshServerTelemetry.ErrorType(failure));
			}
		}
	}

	private sealed class Entry(ISshForwardingProtocol protocol, SshForwardingEndpoint binding, ISshForwardingListener listener)
	{
		public ISshForwardingProtocol Protocol => protocol;

		public SshForwardingEndpoint Binding => binding;

		public ISshForwardingListener Listener => listener;

		/// <summary>Gets what ends the accepting. It has no timer, so it is not disposed.</summary>
		public CancellationTokenSource Stopped { get; } = new();

		public Task? Accepting { get; set; }
	}

	private sealed class Asked(
		string requestName,
		Func<ISshConnection, ReadOnlyMemory<byte>, CancellationToken, ValueTask<SshRequestReply>> answer) : ISshGlobalRequestHandler
	{
		public string RequestName => requestName;

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			answer(connection, request.Data, cancellationToken);
	}
}
