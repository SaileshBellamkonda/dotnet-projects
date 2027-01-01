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

/// <summary>Answers <c>x11-req</c> on a server: it listens for the session's X programs where the server allows it.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.1.
/// </para>
/// </remarks>
internal sealed class SshX11RequestHandler(IServiceProvider provider, string? builderName, TimeProvider time, ILogger? logger)
	: ISshServerForwardingRequestHandler, ISshUserScoped
{
	private const int LONGEST_PROTOCOL_NAME = 64;
	private const int LONGEST_COOKIE_TEXT = 1024;

	public string ChannelType => SshChannelTypes.SESSION;

	public string RequestName => SshX11Names.REQUEST;

	public SshForwardingContext? DescribeForwarding(ISshChannel channel, SshRequest request) =>
		// Only a server listens: a registration that serves both sides must not let a server make a client listen.
		channel.Connection.IsServer && TryRead(request.Data.Span, out _) && !SshX11ServerSession.IsReserved(channel) && Factory() is not null
			? new SshForwardingContext
			{
				Connection = channel.Connection,
				Operation = SshForwardingOperation.Listen,
				ProtocolName = SshX11ListenerFactory.PROTOCOL_NAME,
				Endpoint = new SshForwardingEndpoint("127.0.0.1", 0),
			}
			: null;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes or starts what it is given.")]
	public async ValueTask<ISshServerPendingForwarding?> ForwardAsync(
		ISshChannel channel,
		SshRequest request,
		CancellationToken cancellationToken = default)
	{
		if (!channel.Connection.IsServer
			|| !TryRead(request.Data.Span, out Asked asked)
			|| Factory() is not { } factory
			|| SshX11ServerSession.Reserve(channel) is not { } session)
		{
			return null;
		}

		ISshForwardingListener? listener = null;

		try
		{
			listener = await factory
				.ListenAsync(new SshForwardingEndpoint("127.0.0.1", 0), cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or SocketException)
		{
			SshX11Log.ListeningFailed(logger, SshX11Telemetry.ErrorType(exception));
		}
		finally
		{
			if (listener is null)
			{
				SshX11ServerSession.Release(channel);
			}
		}

		return listener is null ? null : new Pending(this, channel, session, listener, asked);
	}

	private ISshForwardingListenerFactory? Factory() => provider
		.GetSshHandlers<ISshForwardingListenerFactory>(builderName, SshBuilderRole.Server)
		.LastOrDefault(static item => item.ProtocolName == SshX11ListenerFactory.PROTOCOL_NAME);

	private void Serve(SshX11ServerSession session, ISshForwardingListener listener, Asked asked) => session.Start(listener, asked, time, logger);

	private sealed class Pending(
		SshX11RequestHandler owner,
		ISshChannel channel,
		SshX11ServerSession session,
		ISshForwardingListener listener,
		Asked asked) : ISshServerPendingForwarding
	{
		private int _done;

		public SshForwardingEndpoint Binding => listener.Binding;

		public void Start()
		{
			if (Interlocked.Exchange(ref _done, 1) == 0)
			{
				owner.Serve(session, listener, asked);
			}
		}

		public async ValueTask DisposeAsync()
		{
			if (Interlocked.Exchange(ref _done, 1) == 0)
			{
				SshX11ServerSession.Release(channel);
				await listener.DisposeAsync().ConfigureAwait(false);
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

	/// <summary>What a request holds.</summary>
	internal readonly record struct Asked(bool SingleConnection, string Protocol, byte[] Cookie, uint Screen);
}
