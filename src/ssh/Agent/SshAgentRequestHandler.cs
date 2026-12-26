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
/// Nothing is made unless a forwarding policy allows listening for the protocol
/// <see cref="SshAgentListenerFactory.PROTOCOL_NAME"/>. The server's own authorization policies and key restrictions are
/// applied before the handler is asked.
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
	string optionsName) : ISshChannelRequestHandler, ISshUserScoped
{
	public string ChannelType => SshAgentForwardingNames.SESSION;

	public string RequestName => requestName;

	public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
	{
		// Only a server makes an endpoint: a registration that serves both sides must not let a server make one here.
		if (!channel.Connection.IsServer || SshAgentServerSession.Reserve(channel) is not { } session)
		{
			return false;
		}

		ILogger logger = (ILogger?)provider.GetService<ILogger<SshAgentListenerFactory>>() ?? NullLogger.Instance;
		bool started = false;

		try
		{
			ISshForwardingListenerFactory? factory = provider
				.GetSshHandlers<ISshForwardingListenerFactory>(builderName, SshBuilderRole.Server)
				.LastOrDefault(static item => item.ProtocolName == SshAgentListenerFactory.PROTOCOL_NAME);

			if (factory is null || !await AllowsAsync(channel.Connection, logger, cancellationToken).ConfigureAwait(false))
			{
				return false;
			}

			ISshForwardingListener listener = await factory
				.ListenAsync(new SshForwardingEndpoint(string.Empty, 0), cancellationToken)
				.ConfigureAwait(false);
			SshAgentForwardingOptions options = provider.GetRequiredService<IOptionsMonitor<SshAgentForwardingOptions>>().Get(optionsName);
			session.Start(listener, channelType, options.MaximumChannels, provider.GetService<TimeProvider>() ?? TimeProvider.System, logger);
			started = true;

			return true;
		}
		catch (IOException exception)
		{
			string errorType = exception.GetType().Name;
			SshAgentLog.EndpointFailed(logger, errorType);

			return false;
		}
		finally
		{
			if (!started)
			{
				SshAgentServerSession.Release(channel);
			}
		}
	}

	// The rule of the server for its own forwardings: one refusal refuses, a restriction grants nothing, and a policy
	// that fails refuses.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy that fails refuses.")]
	private async ValueTask<bool> AllowsAsync(ISshConnection connection, ILogger logger, CancellationToken cancellationToken)
	{
		SshForwardingContext context = new()
		{
			Connection = connection,
			Operation = SshForwardingOperation.Listen,
			ProtocolName = SshAgentListenerFactory.PROTOCOL_NAME,
			Endpoint = new SshForwardingEndpoint(string.Empty, 0),
		};
		bool granted = false;

		foreach (ISshForwardingPolicy policy in provider.GetSshHandlers<ISshForwardingPolicy>(builderName, SshBuilderRole.Server))
		{
			try
			{
				SshForwardingDecision decision = await policy.AuthorizeAsync(context, cancellationToken).ConfigureAwait(false);

				if (decision is not (SshForwardingDecision.Abstain or SshForwardingDecision.Allow))
				{
					return false;
				}

				granted |= decision == SshForwardingDecision.Allow && policy is not ISshForwardingRestriction;
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				string errorType = exception.GetType().Name;
				SshAgentLog.EndpointFailed(logger, errorType);

				return false;
			}
		}

		return granted;
	}
}
