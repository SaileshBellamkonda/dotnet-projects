// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.UserProcess;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The listeners of the endpoints of sessions, on a server with operating system accounts.</summary>
/// <remarks>Specification: RFC 4254 section 6.3; RFC 9987 section 7.</remarks>
internal sealed partial class SshAuthorityListeners
{
	// An endpoint of a session: the server names the place, so no key option or lookup applies, and the forwarding policies
	// decide as they do for the handler of the feature. What the process of the account answers is checked, and the trail
	// says what was listened on, or that nothing was.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The entry owns the listener and disposes of it.")]
	public async ValueTask<(SshAuthorityListener Listener, string? AuthorityPath)?> ListenForAccountAsync(
		ISshConnection connection,
		string protocolName,
		SshAccountForwardingRequest asked,
		SshForwardingAsk request,
		CancellationToken cancellationToken)
	{
		SshForwardingContext context = new()
		{
			Connection = connection,
			Operation = SshForwardingOperation.Listen,
			ProtocolName = protocolName,
			Endpoint = asked.Binding,
		};

		if (server.UserPrograms is not { } programs
			|| !await SshAuthorityForwarding.DecidesAsync(server, context, request, cancellationToken).ConfigureAwait(false)
			|| !Reserve(protocolName, asked.Binding))
		{
			return null;
		}

		(SshAuthorityListener Listener, string? AuthorityPath)? made = null;
		bool reached = false;

		try
		{
			_ = await SshAuthorityForwarding.PassAsync(
				server,
				context,
				request,
				async token =>
				{
					reached = true;
					made = await OpenEndpointAsync(programs, protocolName, asked, token).ConfigureAwait(false);

					return made is not null;
				},
				cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// The place is given back where the process of the account was not asked.
			if (!reached)
			{
				_ = Keep(entry: null);
			}
		}

		return made;
	}

	private async ValueTask<(SshAuthorityListener Listener, string? AuthorityPath)?> OpenEndpointAsync(
		SshUserPrograms programs,
		string protocolName,
		SshAccountForwardingRequest asked,
		CancellationToken cancellationToken = default)
	{
		Entry? entry = null;
		string? authorityPath = null;
		bool kept = false;

		try
		{
			(entry, authorityPath) = await OpenAccountAsync(programs, protocolName, asked, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// The place is taken by the entry or given back.
			kept = Keep(entry);
		}

		if (entry is null)
		{
			_ = await SshAuthorityForwarding.RecordAsync(server, SshAuditOutcome.Failure, "listen", asked.Binding, cancellationToken)
				.ConfigureAwait(false);

			return null;
		}

		if (!kept)
		{
			await CloseAsync(entry).ConfigureAwait(false);

			return null;
		}

		return (new SshAuthorityListener(entry.Id, protocolName, entry.Binding), authorityPath);
	}

	// The listener with its authority file and its admission, once the trail says so; null when any of it fails.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The entry owns the listener and disposes of it.")]
	private async Task<(Entry? Entry, string? AuthorityPath)> OpenAccountAsync(
		SshUserPrograms programs,
		string protocolName,
		SshAccountForwardingRequest asked,
		CancellationToken cancellationToken)
	{
		ISshForwardingListener? listener = null;
		Entry? entry = null;
		string? authorityPath = null;

		try
		{
			listener = await programs.ListenerFactory(protocolName, asked.IsAnswer)
				.ListenAsync(asked.Binding, cancellationToken)
				.ConfigureAwait(false);

			if (asked.Authority is { } authority)
			{
				authorityPath = await programs.WriteAuthorityAsync(listener, authority, cancellationToken).ConfigureAwait(false)
					?? throw new IOException("The authority file of the display was not written.");
			}

			if (await SshAuthorityForwarding.RecordAsync(server, SshAuditOutcome.Success, "listen", listener.Binding, cancellationToken)
				.ConfigureAwait(false))
			{
				entry = new Entry(protocolName, listener.Binding, asked.Admit?.Invoke(listener) ?? listener);
			}
		}
		// A time that ran out cancels too.
		catch (Exception failure) when (failure is IOException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
		{
			SshServerLog.ListeningFailed(server.Settings.Logger, server.Id, SshServerTelemetry.ErrorType(failure));
		}
		finally
		{
			if (entry is null && listener is not null)
			{
				await listener.DisposeAsync().ConfigureAwait(false);
			}
		}

		return (entry, authorityPath);
	}
}
