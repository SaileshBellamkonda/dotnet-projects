// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The channel that a forwarding protocol opens to a target. Nothing is connected to before the key attributes and then
/// the forwarding policies have allowed it, and with no policy that allows it nothing ever is.
/// </summary>
/// <remarks>
/// <para>
/// A name is resolved once, the policies see the address, and that address is connected to. A name that does not resolve
/// is judged without one and then not connected to, as connecting by name would resolve it again. A target without a
/// port names no place on the network: it is judged as it is and left to the connector.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.2; RFC 4819 section 4.1.
/// </para>
/// </remarks>
internal sealed class SshServerForwardingChannel(SshServerConnection server, ISshForwardingProtocol protocol, ISshForwardingConnector connector)
	: ISshChannelHandler
{
	// How long a client may stay silent after the target has sent all it has. TCP does not tell a target that closed from
	// one that only stopped sending, so without this a channel whose client waits would stay open.
	private static readonly TimeSpan Linger = TimeSpan.FromSeconds(5);

	public string ChannelType => protocol.DirectChannelType;

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		SshForwardingOpen open = Decode(request.Data);
		SshForwardingEndpoint target = open.Target;

		if (string.IsNullOrEmpty(target.Address)
			|| !SshKeyRestrictions.PermitsForwardTo(server.User.KeyOptions, target.Address)
			|| !server.Settings.MayAllowForwarding)
		{
			throw Prohibited();
		}

		// A protocol of a consumer need not name a place on the network, and then has no port.
		bool networked = target.Port is > 0 and <= IPEndPoint.MaxPort;
		IPAddress? address = networked ? await ResolveAsync(server, target.Address, cancellationToken).ConfigureAwait(false) : null;

		// Connecting to the unspecified address reaches this machine, past a rule about its loopback addresses.
		if (address is not null && (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)))
		{
			throw Prohibited();
		}

		SshForwardingContext context = new()
		{
			Connection = request.Connection,
			Operation = SshForwardingOperation.Connect,
			ProtocolName = protocol.Name,
			Endpoint = target,
			ResolvedAddress = address,
			Originator = open.Originator,
		};

		if (!await AllowsAsync(server, context, cancellationToken).ConfigureAwait(false))
		{
			throw Prohibited();
		}

		if (networked && address is null)
		{
			throw Unreachable();
		}

		SshForwardingEndpoint judged = address is null ? target : new SshForwardingEndpoint(address.ToString(), target.Port);
		ISshForwardedConnection connected = await ConnectAsync(judged, cancellationToken).ConfigureAwait(false);

		await using (connected.ConfigureAwait(false))
		{
			ISshChannel channel = await request.AcceptAsync(new SshChannelOptions { IsForwarding = true }, cancellationToken).ConfigureAwait(false);
			await SshDuplexRelay.RelayAsync(channel, connected, Linger, server.Settings.TimeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	private static SshChannelOpenException Prohibited() => new("The forwarding was refused.")
	{
		FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
	};

	// What went wrong is not the client's to know.
	private static SshChannelOpenException Unreachable() => new("The target could not be connected.")
	{
		FailureReason = SshChannelOpenFailureReason.ConnectFailed,
	};

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A protocol of a consumer refuses what it cannot read.")]
	private SshForwardingOpen Decode(ReadOnlyMemory<byte> data)
	{
		try
		{
			return protocol.DecodeChannelOpen(data.Span);
		}
		catch (Exception)
		{
			throw Prohibited();
		}
	}

	/// <summary>
	/// Gets the address that a name or an address stands for, which is then connected to or listened on;
	/// <see langword="null"/> when it does not resolve in time.
	/// </summary>
	internal static async Task<IPAddress?> ResolveAsync(SshServerConnection server, string name, CancellationToken cancellationToken)
	{
		if (IPAddress.TryParse(name, out IPAddress? literal))
		{
			return Plain(literal);
		}

		using CancellationTokenSource timeout = new(server.Settings.Limits.ForwardingConnectTimeout, server.Settings.TimeProvider);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

		try
		{
			IPAddress[] found = await Dns.GetHostAddressesAsync(name, either.Token).ConfigureAwait(false);

			// One address is judged. IPv4 first, as a name such as localhost often stands for a service that listens there.
			return found.OrderBy(static address => address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Select(Plain).FirstOrDefault();
		}
		catch (Exception exception) when (exception is SocketException or ArgumentException)
		{
			return null;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return null;
		}
	}

	private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

	// One denial wins, one allowance is needed, and there is nobody to ask for an approval.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy that fails denies.")]
	internal static async ValueTask<bool> AllowsAsync(SshServerConnection server, SshForwardingContext context, CancellationToken cancellationToken)
	{
		bool granted = false;

		foreach (ISshForwardingPolicy policy in server.Settings.ForwardingPolicies)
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
				SshServerLog.PolicyFailed(server.Settings.Logger, SshServerTelemetry.ErrorType(exception));

				return false;
			}
		}

		return granted;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops the connect refuses the channel.")]
	private async Task<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken)
	{
		try
		{
			return await connector
				.ConnectWithinAsync(target, server.Settings.Limits.ForwardingConnectTimeout, server.Settings.TimeProvider, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			throw Unreachable();
		}
	}
}
