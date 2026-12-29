// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Serves the agent channels a server opens on a client.
/// </summary>
/// <remarks>
/// <para>
/// A channel is taken only while a session that asked for the agent is open. Unless every request is to pass, listing,
/// signing, <c>query</c> and removing reach the agent and every other request is answered with failure.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 7.3 and 10.
/// </para>
/// </remarks>
internal sealed class SshAgentChannelHandler(
	string channelType,
	IOptionsMonitor<SshAgentForwardingOptions> options,
	string optionsName,
	TimeProvider time,
	ILogger logger) : ISshChannelHandler
{
	// The longest message a forwarded channel carries in either direction.
	// Gap KEY-G8.
	private const int MAXIMUM_MESSAGE_LENGTH = 256 * 1024;

	private static readonly TimeSpan Linger = TimeSpan.FromSeconds(5);

	public string ChannelType => channelType;

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops the agent from being reached refuses the channel.")]
	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		SshAgentForwardingOptions settings = options.Get(optionsName);

		if (SshAgentClientForwarding.Find(request.Connection) is not { } forwarding || forwarding.AgentFor(channelType) is not { } agent)
		{
			throw new SshChannelOpenException("The agent was not forwarded.")
			{
				FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
			};
		}

		if (!forwarding.TryEnter(settings.MaximumChannels))
		{
			throw new SshChannelOpenException("Too many agent channels are open.")
			{
				FailureReason = SshChannelOpenFailureReason.ResourceShortage,
			};
		}

		try
		{
			ISshDuplex local;

			try
			{
				local = await agent.ConnectAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				string errorType = exception.GetType().Name;
				SshAgentLog.ChannelFailed(logger, errorType);

				throw new SshChannelOpenException("The agent cannot be reached.", exception)
				{
					FailureReason = SshChannelOpenFailureReason.ConnectFailed,
				};
			}

			await using (local.ConfigureAwait(false))
			{
				ISshChannel channel = await request
					.AcceptAsync(new SshChannelOptions { IsForwarding = true }, cancellationToken)
					.ConfigureAwait(false);

				await using (channel.ConfigureAwait(false))
				{
					if (settings.PassAllRequests)
					{
						await SshDuplexRelay.RelayAsync(channel, local, Linger, time, cancellationToken).ConfigureAwait(false);
					}
					else
					{
						await FilterAsync(channel.Stream, local.Stream, cancellationToken).ConfigureAwait(false);
					}
				}
			}
		}
		finally
		{
			forwarding.Exit();
		}
	}

	// Adding a key, locking and unlocking are for the owner of the agent, not for whoever runs on the server.
	private static bool IsServed(byte[] request) => request[0] switch
	{
		SshAgentMessages.REQUEST_IDENTITIES or SshAgentMessages.SIGN_REQUEST => true,
		SshAgentMessages.REMOVE_IDENTITY or SshAgentMessages.REMOVE_ALL_IDENTITIES or SshAgentMessages.REMOVE_SMARTCARD_KEY => true,
		SshAgentMessages.EXTENSION => request.AsSpan().SequenceEqual(SshAgentFrames.Message(SshAgentMessages.EXTENSION, "query"u8)),
		_ => false,
	};

	// One request at a time: the reply of the agent goes back before the next request is read.
	private async Task FilterAsync(Stream remote, Stream agent, CancellationToken cancellationToken)
	{
		while (await SshAgentFrames
			// Gap KEY-G14.
			.ReadAsync(remote, MAXIMUM_MESSAGE_LENGTH, length => SshAgentLog.MessageRefused(logger, length), cancellationToken)
			.ConfigureAwait(false) is { } request)
		{
			byte[]? reply = null;

			try
			{
				if (IsServed(request))
				{
					await SshAgentFrames.WriteAsync(agent, request, cancellationToken).ConfigureAwait(false);
					reply = await SshAgentFrames.ReadAsync(agent, MAXIMUM_MESSAGE_LENGTH, refused: null, cancellationToken).ConfigureAwait(false);

					if (reply is null)
					{
						return;
					}
				}

				await SshAgentFrames
					.WriteAsync(remote, reply ?? [SshAgentMessages.FAILURE], cancellationToken)
					.ConfigureAwait(false);
			}
			finally
			{
				CryptographicOperations.ZeroMemory(request);
				CryptographicOperations.ZeroMemory(reply);
			}
		}
	}
}
