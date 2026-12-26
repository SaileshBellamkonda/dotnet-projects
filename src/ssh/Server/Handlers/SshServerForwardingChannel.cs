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
using GoldBull.Ssh.Server.Policy;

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
			|| !SshKeyRestrictions.PermitsForwardTo(server.User.KeyOptions, target.Address, target.Port)
			|| !server.Settings.MayAllowForwarding)
		{
			await DeniedAsync(server, "connect", target, cancellationToken).ConfigureAwait(false);

			throw Prohibited();
		}

		// A protocol of a consumer need not name a place on the network, and then has no port.
		bool networked = target.Port is > 0 and <= IPEndPoint.MaxPort;
		IPAddress? address = networked ? await ResolveAsync(server, target.Address, cancellationToken).ConfigureAwait(false) : null;

		// Connecting to the unspecified address reaches this machine, past a rule about its loopback addresses.
		if (address is not null && (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)))
		{
			await DeniedAsync(server, "connect", target, cancellationToken).ConfigureAwait(false);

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
			_ = await RecordAsync(server, SshAuditOutcome.Failure, "connect", target, cancellationToken).ConfigureAwait(false);

			throw Unreachable();
		}

		SshForwardingEndpoint judged = address is null ? target : new SshForwardingEndpoint(address.ToString(), target.Port);
		ISshForwardedConnection connected;

		try
		{
			connected = await ConnectAsync(judged, cancellationToken).ConfigureAwait(false);
		}
		catch (SshChannelOpenException)
		{
			_ = await RecordAsync(server, SshAuditOutcome.Failure, "connect", target, cancellationToken).ConfigureAwait(false);

			throw;
		}

		await using (connected.ConfigureAwait(false))
		{
			// A target that was reached is closed again where the forwarding cannot be recorded.
			if (!await RecordAsync(server, SshAuditOutcome.Success, "connect", target, cancellationToken).ConfigureAwait(false))
			{
				throw Prohibited();
			}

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
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A resolver is a plug-in; one that fails leaves the name unresolved.")]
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
			// The wait ends with the token even where a resolver does not look at it.
			IReadOnlyList<IPAddress> found = await server.Settings.NameResolver
				.ResolveAsync(name, either.Token)
				.AsTask()
				.WaitAsync(either.Token)
				.ConfigureAwait(false);

			// One address is judged. IPv4 first, as a name such as localhost often stands for a service that listens there.
			return found.OrderBy(static address => address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Select(Plain).FirstOrDefault();
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			// A name that is unknown or does not answer is the client's doing; anything else is the resolver's.
			if (exception is not (SocketException or ArgumentException or OperationCanceledException))
			{
				SshServerLog.PluginFailed(server.Settings.Logger, "name resolver", SshServerTelemetry.ErrorType(exception));
			}

			return null;
		}
	}

	private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

	/// <summary>Asks the forwarding policies, and records a denial.</summary>
	internal static async ValueTask<bool> AllowsAsync(SshServerConnection server, SshForwardingContext context, CancellationToken cancellationToken)
	{
		bool allowed = await DecideAsync(server, context, cancellationToken).ConfigureAwait(false);

		if (!allowed)
		{
			string action = context.Operation == SshForwardingOperation.Listen ? "listen" : "connect";
			await DeniedAsync(server, action, context.Endpoint, cancellationToken).ConfigureAwait(false);
		}

		return allowed;
	}

	// One denial wins and one allowance is needed. What is held needs an approval besides, and a restriction that holds
	// grants nothing.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy that fails denies.")]
	private static async ValueTask<bool> DecideAsync(SshServerConnection server, SshForwardingContext context, CancellationToken cancellationToken)
	{
		bool granted = false;
		bool held = false;

		foreach (ISshForwardingPolicy policy in server.Settings.ForwardingPolicies)
		{
			try
			{
				SshForwardingDecision decision = await policy.AuthorizeAsync(context, cancellationToken).ConfigureAwait(false);

				if (decision is not (SshForwardingDecision.Abstain or SshForwardingDecision.Allow or SshForwardingDecision.RequireApproval))
				{
					return false;
				}

				granted |= decision != SshForwardingDecision.Abstain && policy is not ISshForwardingRestriction;
				held |= decision == SshForwardingDecision.RequireApproval;
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				SshServerLog.PolicyFailed(server.Settings.Logger, SshServerTelemetry.ErrorType(exception));

				return false;
			}
		}

		return granted
			&& (!held || (await server.Approvals.ApproveAsync(new SshApprovalRequest(server.User, context), cancellationToken).ConfigureAwait(false)).Approved);
	}

	/// <summary>Records a forwarding of one kind to or on an endpoint.</summary>
	internal static ValueTask<bool> RecordAsync(
		SshServerConnection server,
		SshAuditOutcome outcome,
		string action,
		SshForwardingEndpoint endpoint,
		CancellationToken cancellationToken) =>
		server.Audit.RecordAsync(SshAuditEventTypes.FORWARDING, outcome, action, Named(endpoint), cancellationToken);

	/// <summary>Records that a forwarding was not allowed.</summary>
	internal static async ValueTask DeniedAsync(
		SshServerConnection server,
		string action,
		SshForwardingEndpoint endpoint,
		CancellationToken cancellationToken) =>
		_ = await server.Audit
			.RecordAsync(SshAuditEventTypes.POLICY_DECISION, SshAuditOutcome.Denied, $"forward-{action}", Named(endpoint), cancellationToken)
			.ConfigureAwait(false);

	// A protocol of a consumer need not name a place on the network, and then has no port.
	private static string Named(SshForwardingEndpoint endpoint) =>
		endpoint.Port is 0 ? endpoint.Address : $"{endpoint.Address}:{endpoint.Port}";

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
