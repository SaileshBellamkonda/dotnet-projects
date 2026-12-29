// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;

using GoldBull.Ssh.Server.Accounts;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>Answers <c>x11-req</c> on a server: it listens for the session's X programs where a policy allows it.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.1.
/// </para>
/// </remarks>
internal sealed class SshX11RequestHandler(IServiceProvider provider, string? builderName, TimeProvider time, ILogger? logger)
	: ISshChannelRequestHandler, ISshUserScoped
{
	private const int LONGEST_PROTOCOL_NAME = 64;
	private const int LONGEST_COOKIE_TEXT = 1024;

	public string ChannelType => SshChannelTypes.SESSION;

	public string RequestName => SshX11Names.REQUEST;

	public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
	{
		// Only a server listens: a registration that serves both sides must not let a server make a client listen.
		if (!channel.Connection.IsServer
			|| !TryRead(request.Data.Span, out Asked asked)
			|| SshX11ServerSession.Reserve(channel) is not { } session)
		{
			return false;
		}

		bool started = false;

		try
		{
			ISshForwardingListenerFactory? factory = provider
				.GetSshHandlers<ISshForwardingListenerFactory>(builderName, SshBuilderRole.Server)
				.LastOrDefault(static item => item.ProtocolName == SshX11ListenerFactory.PROTOCOL_NAME);

			if (factory is null || !await AllowsAsync(channel.Connection, cancellationToken).ConfigureAwait(false))
			{
				return false;
			}

			ISshForwardingListener listener = await factory
				.ListenAsync(new SshForwardingEndpoint("127.0.0.1", 0), cancellationToken)
				.ConfigureAwait(false);
			session.Start(listener, asked, time, logger);
			started = true;

			return true;
		}
		catch (Exception exception) when (exception is IOException or SocketException)
		{
			SshX11Log.ListeningFailed(logger, SshX11Telemetry.ErrorType(exception));

			return false;
		}
		finally
		{
			if (!started)
			{
				SshX11ServerSession.Release(channel);
			}
		}
	}

	// The cookie goes into the authority file of the programs, so only hexadecimal digits pass, and the protocol name
	// only visible ASCII.
	internal static bool TryRead(ReadOnlySpan<byte> data, out Asked asked)
	{
		asked = default;

		try
		{
			SshDataReader reader = new(data);
			bool single = reader.ReadBoolean();
			string protocol = reader.ReadText();
			string cookie = reader.ReadText();
			uint screen = reader.ReadUInt32();

			if (protocol.Length is 0 or > LONGEST_PROTOCOL_NAME
				|| protocol.AsSpan().ContainsAnyExceptInRange('!', '~')
				|| cookie.Length is 0 or > LONGEST_COOKIE_TEXT
				|| cookie.Length % 2 != 0
				|| !cookie.All(char.IsAsciiHexDigit)
				|| screen > ushort.MaxValue)
			{
				return false;
			}

			asked = new Asked(single, protocol, Convert.FromHexString(cookie), screen);

			return true;
		}
		catch (SshException)
		{
			return false;
		}
	}

	// The rule of the server for its own forwardings: one refusal refuses, a restriction grants nothing, and a policy
	// that fails refuses.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy that fails refuses.")]
	private async ValueTask<bool> AllowsAsync(ISshConnection connection, CancellationToken cancellationToken)
	{
		SshForwardingContext context = new()
		{
			Connection = connection,
			Operation = SshForwardingOperation.Listen,
			ProtocolName = SshX11ListenerFactory.PROTOCOL_NAME,
			Endpoint = new SshForwardingEndpoint("127.0.0.1", 0),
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
				SshX11Log.ListeningFailed(logger, SshX11Telemetry.ErrorType(exception));

				return false;
			}
		}

		return granted;
	}

	/// <summary>What a request holds.</summary>
	internal readonly record struct Asked(bool SingleConnection, string Protocol, byte[] Cookie, uint Screen);
}
