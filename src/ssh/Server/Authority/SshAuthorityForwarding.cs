// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Authority;

// What the client asked, which a forwarding answers, and the allowance of that where it waits for the custom slot.
// Specification: none (GoldBull design).
internal sealed record SshForwardingAsk(SshAuthorizationKind Kind, string Name, SshPendingAllowance? Allowance = null);

/// <summary>
/// The decisions about forwarding. Nothing is connected to or listened on before the key attributes and then the
/// forwarding policies have allowed it, and with no policy that allows it nothing ever is.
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
internal static class SshAuthorityForwarding
{
	/// <summary>Judges the target of a forwarding channel and connects to it.</summary>
	/// <exception cref="SshChannelOpenException">Thrown when it is refused or cannot be connected.</exception>
	public static async ValueTask<ISshForwardedConnection> ConnectAsync(
		SshServerConnection server,
		ISshConnection connection,
		string channelType,
		SshForwardingOpen open,
		CancellationToken cancellationToken)
	{
		(ISshForwardingProtocol protocol, ISshForwardingConnector connector) =
			server.Settings.Forwardings.First(forwarding => forwarding.Protocol.DirectChannelType == channelType);
		SshForwardingEndpoint target = open.Target;

		// With accounts the process of the account connects, on what is judged here, or nothing does.
		if (server.Settings.RunsAsAccount)
		{
			connector = server.UserPrograms?.Connector(protocol.Name) ?? throw Prohibited();
		}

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
			Connection = connection,
			Operation = SshForwardingOperation.Connect,
			ProtocolName = protocol.Name,
			Endpoint = target,
			ResolvedAddress = address,
			Originator = open.Originator,
		};

		SshForwardingAsk ask = new(SshAuthorizationKind.ChannelOpen, channelType);

		if (!await DecidesAsync(server, context, ask, cancellationToken).ConfigureAwait(false))
		{
			throw Prohibited();
		}

		if (networked && address is null)
		{
			_ = await RecordAsync(server, SshAuditOutcome.Failure, "connect", target, cancellationToken).ConfigureAwait(false);

			throw Unreachable();
		}

		ISshForwardedConnection? carried = null;

		bool passed = await PassAsync(
			server,
			context,
			ask,
			async token =>
			{
				carried = await CarriedAsync(server, connector, target, address, token).ConfigureAwait(false);

				return true;
			},
			cancellationToken).ConfigureAwait(false);

		return passed ? carried! : throw Prohibited();
	}

	// Connects to what was judged, and records it.
	private static async ValueTask<ISshForwardedConnection> CarriedAsync(
		SshServerConnection server,
		ISshForwardingConnector connector,
		SshForwardingEndpoint target,
		IPAddress? address,
		CancellationToken cancellationToken = default)
	{
		SshForwardingEndpoint judged = address is null ? target : new SshForwardingEndpoint(address.ToString(), target.Port);
		ISshForwardedConnection connected;

		try
		{
			connected = await DialAsync(server, connector, judged, cancellationToken).ConfigureAwait(false);
		}
		catch (SshChannelOpenException)
		{
			_ = await RecordAsync(server, SshAuditOutcome.Failure, "connect", target, cancellationToken).ConfigureAwait(false);

			throw;
		}

		bool recorded = false;

		try
		{
			recorded = await RecordAsync(server, SshAuditOutcome.Success, "connect", target, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// A target that was reached is closed again where the forwarding cannot be recorded.
			if (!recorded)
			{
				await connected.DisposeAsync().ConfigureAwait(false);
			}
		}

		return recorded ? connected : throw Prohibited();
	}

	/// <summary>
	/// Gets the address that a name or an address stands for, which is then connected to or listened on;
	/// <see langword="null"/> when it does not resolve in time.
	/// </summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A resolver is a plug-in; one that fails leaves the name unresolved.")]
	public static async Task<IPAddress?> ResolveAsync(SshServerConnection server, string name, CancellationToken cancellationToken)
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

	/// <summary>Asks the forwarding policies, and records a denial.</summary>
	public static async ValueTask<bool> DecidesAsync(
		SshServerConnection server,
		SshForwardingContext context,
		SshForwardingAsk asked,
		CancellationToken cancellationToken = default)
	{
		if (await DecideAsync(server, context, cancellationToken).ConfigureAwait(false))
		{
			return true;
		}

		// The request that asks for it was allowed all the same.
		if (asked.Allowance is { } allowance)
		{
			_ = await allowance.RecordAsync(cancellationToken).ConfigureAwait(false);
		}

		await DeniedAsync(server, Action(context), context.Endpoint, cancellationToken).ConfigureAwait(false);

		return false;
	}

	/// <summary>The custom slot of a forwarding that the policies allow, ahead of what connects or listens.</summary>
	/// <returns><see langword="false"/> when a middleware refused, which is recorded, or what follows says so.</returns>
	public static ValueTask<bool> PassAsync(
		SshServerConnection server,
		SshForwardingContext context,
		SshForwardingAsk asked,
		Func<CancellationToken, ValueTask<bool>> next,
		CancellationToken cancellationToken = default) =>
		SshServerRequestPipeline.PassAsync(
			server,
			() => SshServerMiddlewareContexts.Forwarding(server, context, asked, KindOf(server, context.ProtocolName)),
			async token => (asked.Allowance is not { } allowance || await allowance.RecordAsync(token).ConfigureAwait(false))
				&& await next(token).ConfigureAwait(false),
			async (middleware, token) =>
			{
				asked.Allowance?.Withhold();
				_ = await server.Audit
					.RecordAsync(
						new SshAuditEvent
						{
							Type = SshAuditEventTypes.POLICY_DECISION,
							Time = default,
							Outcome = SshAuditOutcome.Denied,
							Action = $"forward-{Action(context)}",
							Target = Named(context.Endpoint),
							Properties = SshServerAudit.Named(middleware),
						},
						token)
					.ConfigureAwait(false);
			},
			cancellationToken);

	private static string Action(SshForwardingContext context) =>
		context.Operation == SshForwardingOperation.Listen ? "listen" : "connect";

	private static SshForwardingKind KindOf(SshServerConnection server, string protocolName) => protocolName switch
	{
		"tcpip" => SshForwardingKind.Tcp,
		"agent" => SshForwardingKind.Agent,
		"x11" => SshForwardingKind.X11,
		_ => server.Settings.Forwardings.Select(static item => item.Protocol)
			.Concat(server.Settings.ForwardingListeners.Select(static item => item.Protocol))
			.Any(protocol => protocol.Name == protocolName && protocol.DirectChannelType.Contains("streamlocal", StringComparison.Ordinal))
				? SshForwardingKind.UnixSocket
				: SshForwardingKind.Other,
	};

	/// <summary>Records a forwarding of one kind to or on an endpoint.</summary>
	public static ValueTask<bool> RecordAsync(
		SshServerConnection server,
		SshAuditOutcome outcome,
		string action,
		SshForwardingEndpoint endpoint,
		CancellationToken cancellationToken) =>
		server.Audit.RecordAsync(SshAuditEventTypes.FORWARDING, outcome, action, Named(endpoint), cancellationToken);

	/// <summary>Records that a forwarding was not allowed.</summary>
	public static async ValueTask DeniedAsync(
		SshServerConnection server,
		string action,
		SshForwardingEndpoint endpoint,
		CancellationToken cancellationToken) =>
		_ = await server.Audit
			.RecordAsync(SshAuditEventTypes.POLICY_DECISION, SshAuditOutcome.Denied, $"forward-{action}", Named(endpoint), cancellationToken)
			.ConfigureAwait(false);

	private static SshChannelOpenException Prohibited() => new("The forwarding was refused.")
	{
		FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
	};

	// What went wrong is not the client's to know.
	private static SshChannelOpenException Unreachable() => new("The target could not be connected.")
	{
		FailureReason = SshChannelOpenFailureReason.ConnectFailed,
	};

	private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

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

	// A protocol of a consumer need not name a place on the network, and then has no port.
	private static string Named(SshForwardingEndpoint endpoint) =>
		endpoint.Port is 0 ? endpoint.Address : $"{endpoint.Address}:{endpoint.Port}";

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops the connect refuses the channel.")]
	private static async Task<ISshForwardedConnection> DialAsync(
		SshServerConnection server,
		ISshForwardingConnector connector,
		SshForwardingEndpoint target,
		CancellationToken cancellationToken)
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
