// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// What the operation scope may say about the device an operation runs against.
/// </summary>
/// <remarks>
/// <para>
/// The endpoint and the session id go on the span (and the endpoint into Debug log lines) only; the device type, the transport and the credential domain are bounded by the scope before they reach a tag, a
/// log scope or the health. Nothing else about a device (a user, a command, a banner) has a place here.
/// </para>
/// </remarks>
/// <param name="Host">The device host, or <see langword="null"/> when there is none (the span then has no <c>server.address</c>).</param>
/// <param name="Port">The device port, or zero or less when there is none.</param>
/// <param name="DeviceType">The device type as the registry knows it, or <see langword="null"/> when unknown.</param>
/// <param name="TransportName">The key of the session protocol (<see cref="TransportDescriptor.Key"/>), or <see langword="null"/> when it is not known yet.</param>
/// <param name="SessionId">The identifier of the session (a version 7 GUID), or <see langword="null"/> when the operation runs before a session exists.</param>
/// <param name="CredentialDomain">The service key of the client, or <see langword="null"/> for the default domain.</param>
/// <param name="TelemetryName">The value of the protocol attribute that the descriptor of the session protocol of the
/// credential domain declares (<see cref="TransportDescriptor.TelemetryName"/>), or <see langword="null"/> when none
/// was given, which leaves the value to <paramref name="TransportName"/>: the key itself when it has the shape of a
/// protocol key, otherwise <c>other</c>.</param>
/// <param name="NetworkTransport">The network transport under the protocol; TCP for every command-line transport.</param>
/// <param name="OperationName">The name of a typed operation, which is put on the span of a typed operation only.</param>
/// <param name="Access">The access of a typed operation, which is put on its span and instruments only.</param>
/// <param name="EndpointProtocol">The key of the endpoint protocol whose health the scope counts in, or <see langword="null"/> for a command-line call.</param>
/// <param name="ConnectStepOfAnOperation">Whether the scope is the connect step of a one-shot operation of the runner, whose own scope counts the call.</param>
internal readonly record struct NetTillerOperationContext(
	string? Host,
	int Port,
	string? DeviceType,
	string? TransportName = null,
	Guid? SessionId = null,
	string? CredentialDomain = null,
	string? TelemetryName = null,
	EndpointNetworkTransport NetworkTransport = EndpointNetworkTransport.Tcp,
	string? OperationName = null,
	DeviceOperationAccess Access = DeviceOperationAccess.Unspecified,
	string? EndpointProtocol = null,
	bool ConnectStepOfAnOperation = false);
