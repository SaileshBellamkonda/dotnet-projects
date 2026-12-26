// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>What one server connection listens on for its client.</summary>
/// <remarks>
/// <para>
/// A request is judged by the restrictions of the key and then by the forwarding policies before anything listens. A name
/// is resolved once, before the policies, and the address they saw is what is listened on. A connection has a bounded
/// number of listeners, only it can cancel them, and they are closed when it ends.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2; RFC 4819 section 4.1.
/// </para>
/// </remarks>
internal sealed class SshAuthorityListeners(SshServerConnection server, SshAuthorityStreams streams, Func<bool> open) : IAsyncDisposable
{
	private readonly Lock _gate = new();
	private readonly List<Entry> _entries = [];
	private readonly CancellationTokenSource _closing = new();
	private uint _issued;
	private int _starting;
	private bool _closed;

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
			_ = await SshAuthorityForwarding.RecordAsync(server, SshAuditOutcome.Success, "close", entry.Binding, CancellationToken.None)
				.ConfigureAwait(false);
		}

		_closing.Dispose();
	}

	public async ValueTask<SshAuthorityListener?> ListenAsync(
		ISshConnection connection,
		string protocolName,
		SshForwardingEndpoint requested,
		CancellationToken cancellationToken)
	{
		ISshForwardingListenerFactory factory = server.Settings.ForwardingListeners.First(listener => listener.Protocol.Name == protocolName).Factory;

		// With accounts the process of the account listens, on what is judged here, or nothing does.
		if (server.Settings.RunsAsAccount)
		{
			if (server.UserPrograms is not { } programs)
			{
				return null;
			}

			factory = programs.ListenerFactory(protocolName);
		}

		// No name of the client is looked up where nothing could allow what it asks.
		if (!SshKeyRestrictions.PermitsListenOn(server.User.KeyOptions, requested.Address, requested.Port) || !server.Settings.MayAllowForwarding)
		{
			await SshAuthorityForwarding.DeniedAsync(server, "listen", requested, cancellationToken).ConfigureAwait(false);

			return null;
		}

		// RFC 4254 section 7.1: the empty address is every address, and localhost the loopback ones, of every family.
		bool anyAddress = requested.Address.Length == 0;
		bool loopback = string.Equals(requested.Address, "localhost", StringComparison.OrdinalIgnoreCase);
		IPAddress? address = anyAddress ? IPAddress.Any
			: loopback ? IPAddress.Loopback
			: await SshAuthorityForwarding.ResolveAsync(server, requested.Address, cancellationToken).ConfigureAwait(false);

		SshForwardingContext context = new()
		{
			Connection = connection,
			Operation = SshForwardingOperation.Listen,
			ProtocolName = protocolName,
			Endpoint = requested,
			ResolvedAddress = address,
		};

		// A name that did not resolve was judged without an address, and listening on it would resolve it again.
		if (!await SshAuthorityForwarding.AllowsAsync(server, context, cancellationToken).ConfigureAwait(false)
			|| address is null
			|| !Reserve(protocolName, requested))
		{
			return null;
		}

		if (!await SshAuthorityForwarding.RecordAsync(server, SshAuditOutcome.Success, "listen", requested, cancellationToken)
			.ConfigureAwait(false))
		{
			// The place is given back.
			_ = Keep(entry: null);

			return null;
		}

		Entry? entry = null;
		bool kept = false;

		try
		{
			SshForwardingEndpoint judged = anyAddress || loopback ? requested : requested with { Address = address.ToString() };
			ISshForwardingListener listener = await factory.ListenAsync(judged, cancellationToken).ConfigureAwait(false);
			entry = new Entry(protocolName, requested with { Port = listener.Binding.Port }, listener);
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

			return null;
		}

		return new SshAuthorityListener(entry.Id, protocolName, entry.Binding);
	}

	// An endpoint of a session: the server names the place, so no key option or lookup applies, and the forwarding policies
	// decide as they do for the handler of the feature.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The entry owns the listener and disposes of it.")]
	public async ValueTask<SshAuthorityListener?> ListenForAccountAsync(
		ISshConnection connection,
		string protocolName,
		SshForwardingEndpoint binding,
		bool single,
		CancellationToken cancellationToken)
	{
		SshForwardingContext context = new()
		{
			Connection = connection,
			Operation = SshForwardingOperation.Listen,
			ProtocolName = protocolName,
			Endpoint = binding,
		};

		if (server.UserPrograms is not { } programs
			|| !await SshAuthorityForwarding.AllowsAsync(server, context, cancellationToken).ConfigureAwait(false)
			|| !Reserve(protocolName, binding))
		{
			return null;
		}

		Entry? entry = null;
		bool kept = false;

		try
		{
			if (!await SshAuthorityForwarding.RecordAsync(server, SshAuditOutcome.Success, "listen", binding, cancellationToken)
				.ConfigureAwait(false))
			{
				return null;
			}

			ISshForwardingListener listener = await programs.ListenerFactory(protocolName)
				.ListenAsync(binding, cancellationToken)
				.ConfigureAwait(false);
			entry = new Entry(protocolName, listener.Binding, single ? new SingleListener(listener) : listener);
		}
		catch (Exception failure) when (failure is IOException)
		{
			SshServerLog.ListeningFailed(server.Settings.Logger, server.Id, SshServerTelemetry.ErrorType(failure));
		}
		finally
		{
			kept = Keep(entry);
		}

		if (entry is null)
		{
			return null;
		}

		if (!kept)
		{
			await CloseAsync(entry).ConfigureAwait(false);

			return null;
		}

		return new SshAuthorityListener(entry.Id, protocolName, entry.Binding);
	}

	public void StartAccepting(
		SshAuthorityListener listener,
		Func<SshForwardingOpen, SshAuthorityStreamId, CancellationToken, Task> carry)
	{
		lock (_gate)
		{
			// One that was cancelled meanwhile accepts nothing.
			if (open() && _entries.Find(item => item.Id == listener.Id) is { Accepting: null } entry)
			{
				entry.Accepting = AcceptAsync(entry, carry);
			}
		}

		SshServerLog.ForwardingListening(server.Settings.Logger, server.Id, listener.ProtocolName);
	}

	public async ValueTask<bool> CancelAsync(string protocolName, SshForwardingEndpoint binding)
	{
		Entry? entry;

		lock (_gate)
		{
			entry = _entries.Find(item => item.ProtocolName == protocolName && item.Binding == binding);

			if (entry is not null)
			{
				_ = _entries.Remove(entry);
			}
		}

		if (entry is null)
		{
			return false;
		}

		await CloseAsync(entry).ConfigureAwait(false);

		return true;
	}

	private bool Reserve(string protocolName, SshForwardingEndpoint requested)
	{
		lock (_gate)
		{
			if (_closed
				|| _entries.Count + _starting >= server.Settings.Limits.MaximumForwardingListeners
				|| (requested.Port != 0 && _entries.Exists(item => item.ProtocolName == protocolName && item.Binding == requested)))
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
		bool closing = !open();

		lock (_gate)
		{
			_starting--;

			if (entry is null || _closed || closing)
			{
				return false;
			}

			entry.Id = ++_issued;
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
	private async Task AcceptAsync(Entry entry, Func<SshForwardingOpen, SshAuthorityStreamId, CancellationToken, Task> carry)
	{
		// Out of the gate, which the caller holds, before anything of the listener runs.
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		CancellationToken stopped = entry.Stopped.Token;

		try
		{
			while (!stopped.IsCancellationRequested)
			{
				ISshForwardedConnection accepted = await entry.Listener.AcceptAsync(stopped).ConfigureAwait(false);
				_ = CarryAsync(entry, accepted, carry);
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
	private async Task CarryAsync(
		Entry entry,
		ISshForwardedConnection accepted,
		Func<SshForwardingOpen, SshAuthorityStreamId, CancellationToken, Task> carry)
	{
		using IDisposable working = server.Work.Enter();
		SshAuthorityStreamId stream;

		try
		{
			stream = streams.Issue(accepted);
		}
		catch (InvalidOperationException)
		{
			// The connection is closing, so nothing takes what arrived.
			await accepted.DisposeAsync().ConfigureAwait(false);

			return;
		}

		try
		{
			// Read before anything is awaited: the source is disposed when the connection has ended.
			CancellationToken closing = _closing.Token;
			SshForwardingOpen from = new(entry.Binding, accepted.Originator ?? new SshForwardingEndpoint(string.Empty, 0));

			if (!await SshAuthorityForwarding.RecordAsync(server, SshAuditOutcome.Success, "accept", entry.Binding, closing)
				.ConfigureAwait(false))
			{
				return;
			}

			await carry(from, stream, closing).ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			// The client refused, or a side broke. The connection is closed, which is all there is to do.
			SshServerLog.ForwardedConnectionEnded(server.Settings.Logger, server.Id, SshServerTelemetry.ErrorType(failure));
		}
		finally
		{
			await streams.ReleaseAsync(stream).ConfigureAwait(false);
		}
	}

	// Takes one connection; the next accept waits until the listener is cancelled.
	private sealed class SingleListener(ISshForwardingListener inner) : ISshForwardingListener
	{
		private int _taken;

		public SshForwardingEndpoint Binding => inner.Binding;

		public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
		{
			if (Interlocked.Exchange(ref _taken, 1) != 0)
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}

			return await inner.AcceptAsync(cancellationToken).ConfigureAwait(false);
		}

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}

	private sealed class Entry(string protocolName, SshForwardingEndpoint binding, ISshForwardingListener listener)
	{
		public uint Id { get; set; }

		public string ProtocolName => protocolName;

		public SshForwardingEndpoint Binding => binding;

		public ISshForwardingListener Listener => listener;

		/// <summary>Gets what ends the accepting. It has no timer, so it is not disposed.</summary>
		public CancellationTokenSource Stopped { get; } = new();

		public Task? Accepting { get; set; }
	}
}
