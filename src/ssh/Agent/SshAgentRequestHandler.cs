// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Accounts;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Answers a client that asks a server to forward its agent to a session.
/// </summary>
/// <remarks>
/// <para>
/// The server makes nothing unless a forwarding policy allows listening for the protocol
/// <see cref="SshAgentListenerFactory.PROTOCOL_NAME"/>, with the approver where the policy holds it. Its own authorization
/// policies and key restrictions are applied before.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 7.2 and 10.
/// </para>
/// </remarks>
internal sealed class SshAgentRequestHandler(
	string requestName,
	string channelType,
	IServiceProvider provider,
	string? builderName,
	string optionsName) : ISshServerForwardingRequestHandler, ISshUserScoped
{
	public string ChannelType => SshAgentForwardingNames.SESSION;

	public string RequestName => requestName;

	public SshForwardingContext? DescribeForwarding(ISshChannel channel, SshRequest request) =>
		// Only a server makes an endpoint: a registration that serves both sides must not let a server make one here.
		channel.Connection.IsServer && !SshAgentServerSession.IsReserved(channel) && Factory() is not null
			? new SshForwardingContext
			{
				Connection = channel.Connection,
				Operation = SshForwardingOperation.Listen,
				ProtocolName = SshAgentListenerFactory.PROTOCOL_NAME,
				Endpoint = new SshForwardingEndpoint(string.Empty, 0),
			}
			: null;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes or starts what it is given.")]
	public async ValueTask<ISshServerPendingForwarding?> ForwardAsync(
		ISshChannel channel,
		SshRequest request,
		CancellationToken cancellationToken = default)
	{
		if (!channel.Connection.IsServer || Factory() is not { } factory || SshAgentServerSession.Reserve(channel) is not { } session)
		{
			return null;
		}

		ILogger logger = (ILogger?)provider.GetService<ILogger<SshAgentListenerFactory>>() ?? NullLogger.Instance;
		ISshForwardingListener? listener = null;

		try
		{
			listener = await factory
				.ListenAsync(new SshForwardingEndpoint(string.Empty, 0), cancellationToken)
				.ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			string errorType = exception.GetType().Name;
			SshAgentLog.EndpointFailed(logger, errorType);
		}
		finally
		{
			if (listener is null)
			{
				SshAgentServerSession.Release(channel);
			}
		}

		return listener is null ? null : new Pending(this, channel, session, listener, logger);
	}

	private ISshForwardingListenerFactory? Factory() => provider
		.GetSshHandlers<ISshForwardingListenerFactory>(builderName, SshBuilderRole.Server)
		.LastOrDefault(static item => item.ProtocolName == SshAgentListenerFactory.PROTOCOL_NAME);

	private sealed class Pending(
		SshAgentRequestHandler owner,
		ISshChannel channel,
		SshAgentServerSession session,
		ISshForwardingListener listener,
		ILogger logger) : ISshServerPendingForwarding
	{
		private int _done;

		public SshForwardingEndpoint Binding => listener.Binding;

		public void Start()
		{
			if (Interlocked.Exchange(ref _done, 1) == 0)
			{
				SshAgentForwardingOptions options = owner.Options;
				session.Start(listener, owner.ChannelName, options.MaximumChannels, owner.Time, logger);
			}
		}

		public async ValueTask DisposeAsync()
		{
			if (Interlocked.Exchange(ref _done, 1) == 0)
			{
				SshAgentServerSession.Release(channel);
				await listener.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	private SshAgentForwardingOptions Options => provider.GetRequiredService<IOptionsMonitor<SshAgentForwardingOptions>>().Get(optionsName);

	private string ChannelName => channelType;

	private TimeProvider Time => provider.GetService<TimeProvider>() ?? TimeProvider.System;
}
