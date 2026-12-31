// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// Endpoints for the programs of a session, such as an agent socket: the request has been judged as its handler's, and
// here the forwarding is judged, the process of the account listens, and the variables of the session are set, all from
// the server's own registration. Specification: RFC 4254 section 6.3; RFC 9987 section 7.
internal sealed partial class SshMonitorDispatcher
{
	// The sessions that have an endpoint of a protocol: a session gets one of each.
	private readonly ConcurrentDictionary<(uint Session, string Protocol), bool> _endpoints = new();

	private async Task<(SshMonitorMessage Reply, Action? Sent)> ForwardSessionAsync(
		SshServerConnection host,
		SshMonitorChannel session,
		ISshAccountForwarding forwarding,
		ReadOnlyMemory<byte> data,
		SshForwardingAsk request,
		CancellationToken cancellationToken)
	{
		if (_authority is not SshInProcessAuthority authority
			|| !forwarding.TryRead(data, out SshAccountForwardingRequest? asked)
			|| !_endpoints.TryAdd((session.Id, forwarding.ProtocolName), true))
		{
			return (Refused(SshMonitorRefusal.Denied), null);
		}

		_listened = true;
		(SshAuthorityListener Listener, string? AuthorityPath)? made = null;

		try
		{
			made = await authority
				.ListenForAccountAsync(_connection, forwarding.ProtocolName, asked, request, cancellationToken)
				.ConfigureAwait(false);
		}
		finally
		{
			if (made is null)
			{
				_ = _endpoints.TryRemove((session.Id, forwarding.ProtocolName), out _);
			}
		}

		if (made is not var (listener, authorityPath))
		{
			return (Refused(SshMonitorRefusal.Denied), null);
		}

		// Under the end of the session, which every view of its channel shares.
		Dictionary<string, string> variables = host.SessionVariables.TryGetValue(session.Closed, out IReadOnlyDictionary<string, string>? before)
			? new(before, StringComparer.Ordinal)
			: new(StringComparer.Ordinal);

		foreach ((string name, string value) in asked.Variables(listener.Binding))
		{
			variables[name] = value;
		}

		// The file of this session's display, which the programs' libraries are told of by XAUTHORITY.
		if (authorityPath is not null)
		{
			variables["XAUTHORITY"] = authorityPath;
		}

		host.SessionVariables.AddOrUpdate(session.Closed, variables);

		// The endpoint ends with its session.
		_ = session.Closed.ContinueWith(
			_ => authority.CancelListenAsync(listener.ProtocolName, listener.Binding).AsTask(),
			CancellationToken.None,
			TaskContinuationOptions.None,
			TaskScheduler.Default);

		SshMonitorListening listening = new()
		{
			ListenerId = listener.Id,
			Address = listener.Binding.Address,
			Port = (ushort)listener.Binding.Port,
		};
		int carried = 0;

		return (listening, () => authority.StartAccepting(
			listener,
			async (from, stream, closing) =>
			{
				// Over the limit of the feature, the connection is closed by whoever accepted it.
				if (Interlocked.Increment(ref carried) <= asked.MaximumChannels)
				{
					try
					{
						await CarryAcceptedAsync(host, listener, from, stream, closing).ConfigureAwait(false);
					}
					finally
					{
						_ = Interlocked.Decrement(ref carried);
					}
				}
				else
				{
					_ = Interlocked.Decrement(ref carried);
				}
			}));
	}

}
