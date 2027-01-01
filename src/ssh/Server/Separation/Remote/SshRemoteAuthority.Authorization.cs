// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

// What a handler or a subsystem that runs in this process may do is asked of the monitor, which applies its own rules.
// Specification: RFC 4254 sections 4, 5.1, 5.4 and 6.5.
internal sealed partial class SshRemoteAuthority
{
	/// <summary>Asks the monitor for a file operation of the account.</summary>
	/// <param name="operation">The operation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the outcome, or <see langword="null"/> when it was refused.</returns>
	public async ValueTask<ReadOnlyMemory<byte>?> AskFilesAsync(ReadOnlyMemory<byte> operation, CancellationToken cancellationToken = default) =>
		operation.Length <= SshAccountServiceLimits.MAXIMUM_REQUEST
			&& await AskDecisionAsync(new SshMonitorSftp { Operation = operation.ToArray() }, cancellationToken).ConfigureAwait(false) is SshMonitorSftpResult reply
				? reply.Result
				: null;

	/// <summary>Sends one request of a subsystem that the monitor carries out itself.</summary>
	/// <param name="subsystem">The name of the subsystem, which the monitor has to have allowed.</param>
	/// <param name="operation">The request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the outcome, or <see langword="null"/> when it was refused.</returns>
	public async ValueTask<ReadOnlyMemory<byte>?> AskServiceAsync(string subsystem, ReadOnlyMemory<byte> operation, CancellationToken cancellationToken = default) =>
		operation.Length <= SshAccountServiceLimits.MAXIMUM_REQUEST
			&& await AskDecisionAsync(new SshMonitorService { Subsystem = subsystem, Operation = operation.ToArray() }, cancellationToken)
				.ConfigureAwait(false) is SshMonitorServiceResult reply
				? reply.Result
				: null;

	/// <summary>Asks the monitor whether something of a registered handler or subsystem is allowed.</summary>
	/// <param name="request">What is asked, of which the monitor takes no identity and no target.</param>
	/// <param name="channel">The channel of a channel request, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns whether the monitor allows it.</returns>
	public async ValueTask<bool> AuthorizeAsync(
		SshAuthorizationRequest request,
		ISshChannel? channel,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		SshMonitorAuthorize asked = new()
		{
			ChannelType = request.ChannelType ?? "",
			RequestName = request.RequestName ?? "",
			Data = request.Data.ToArray(),
		};

		switch (request.Kind)
		{
			case SshAuthorizationKind.ChannelOpen:
				asked.Kind = SshMonitorAuthorizeKind.ChannelOpen;
				break;
			case SshAuthorizationKind.GlobalRequest:
				asked.Kind = SshMonitorAuthorizeKind.GlobalRequest;
				break;
			case SshAuthorizationKind.ChannelRequest when channel is null && request.RequestName == SshSessionRequestNames.SUBSYSTEM:
				asked.Kind = SshMonitorAuthorizeKind.Subsystem;
				break;
			case SshAuthorizationKind.ChannelRequest:
				asked.Kind = SshMonitorAuthorizeKind.ChannelRequest;

				if (channel is not null && request.ChannelType == SshChannelTypes.SESSION)
				{
					asked.SessionId = await _channels.GetOrAdd(channel, static _ => Binding()).Task
						.WaitAsync(cancellationToken).ConfigureAwait(false);
				}

				break;
			default:
				return false;
		}

		return asked.Data.Length <= SshMonitorMaximum.REQUEST_DATA
			&& await AskDecisionAsync(asked, cancellationToken).ConfigureAwait(false) is SshMonitorDone;
	}

	/// <summary>Has the monitor judge a request that makes an endpoint for a session, and make it.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the listener, or <see langword="null"/> when refused.</returns>
	public async ValueTask<SshAuthorityListener?> ForwardSessionAsync(
		ISshChannel session,
		ISshAccountForwarding forwarding,
		ReadOnlyMemory<byte> data,
		CancellationToken cancellationToken)
	{
		SshMonitorAuthorize asked = new()
		{
			Kind = SshMonitorAuthorizeKind.ChannelRequest,
			ChannelType = SshChannelTypes.SESSION,
			RequestName = forwarding.RequestName,
			Data = data.ToArray(),
			SessionId = await _channels.GetOrAdd(session, static _ => Binding()).Task.WaitAsync(cancellationToken).ConfigureAwait(false),
		};

		return asked.Data.Length <= SshMonitorMaximum.REQUEST_DATA
			&& await AskDecisionAsync(asked, cancellationToken).ConfigureAwait(false) is SshMonitorListening listening
				? new SshAuthorityListener(
					listening.ListenerId,
					forwarding.ProtocolName,
					new SshForwardingEndpoint(listening.Address, listening.Port))
				: null;
	}
}
