// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Resolves the endpoint a call for a device connects to, by the rule the client itself uses, so that a layer above the client reports and compares the same port the client connects on.
/// </summary>
/// <remarks>
/// <para>
/// A credential domain has one resolver, registered by <c>AddNetTiller</c> for the default domain and, keyed by the service key, for each keyed domain. It reads the options and the session protocol of its own domain: the
/// host and the port come from the target, else from <see cref="NetTillerOptions"/>, and a port that neither names is the default port of the session protocol of the domain
/// (<see cref="TransportDescriptor.DefaultPort"/>), which the protocol package takes from its options or its constant. The core itself knows no port number. A domain that selected no protocol, or a protocol that declares no default
/// port, has no default: a port that is named still resolves, and a port that is not named leaves the endpoint unresolved.
/// </para>
/// <para>
/// The endpoint is the answer to where the call goes, not whether it will succeed. The device type, the driver and the credentials are not judged here: a call for an unsupported device type, or for a driver that does not support the
/// protocol of the domain, is refused when the client resolves the call, and has an endpoint all the same. The workflow steps and the Durable Task activities use the resolver to compare a request with the configured target, to
/// name the device in a log line and to report the port in a result.
/// </para>
/// <para>
/// An implementation is safe for concurrent calls and does no input or output.
/// </para>
/// </remarks>
/// <seealso cref="DeviceEndpoint"/>
public interface IDeviceEndpointResolver
{
	/// <summary>Resolves the endpoint of a target.</summary>
	/// <param name="target">The addressed device. A target that names no host, port or device type resolves with the values of the options of the credential domain.</param>
	/// <param name="endpoint">The endpoint when resolved; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the host and the port are known and the port is from 1 to 65535;
	/// <see langword="false"/> when no host is configured, no port is named and the protocol has no default port, or a port
	/// is out of range. The method does not throw for an unresolved endpoint.</returns>
	/// <remarks>The port is the port of <paramref name="target"/>, else <see cref="NetTillerOptions.Port"/>, else the default port of the session protocol of the credential domain.</remarks>
	bool TryResolve(DeviceTarget target, [NotNullWhen(true)] out DeviceEndpoint? endpoint);
}
