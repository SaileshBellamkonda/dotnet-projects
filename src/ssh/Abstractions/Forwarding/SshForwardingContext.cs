// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Channels;

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// What a forwarding policy is asked to decide on.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2.
/// </para>
/// </remarks>
public sealed class SshForwardingContext
{
	/// <summary>Gets the connection the peer asks on.</summary>
	/// <value>Its <see cref="ISshConnection.UserName"/> names the user on a server.</value>
	public required ISshConnection Connection { get; init; }

	/// <summary>Gets what is asked for.</summary>
	/// <value>The operation.</value>
	public required SshForwardingOperation Operation { get; init; }

	/// <summary>Gets the name of the forwarding protocol.</summary>
	/// <value>The <see cref="ISshForwardingProtocol.Name"/>.</value>
	public required string ProtocolName { get; init; }

	/// <summary>Gets the target or the place to listen on.</summary>
	/// <value>As the peer sent it; no name has been resolved.</value>
	public required SshForwardingEndpoint Endpoint { get; init; }

	/// <summary>Gets the address that is then connected to or listened on.</summary>
	/// <value>
	/// What the name of <see cref="Endpoint"/> resolved to, which is not resolved again; <see langword="null"/> when
	/// there is no network address, and then nothing of that name is connected to or listened on. An IPv4-mapped IPv6
	/// address is given as its IPv4 address. A rule about addresses judges this.
	/// <para>
	/// To listen, the empty address gives <see cref="IPAddress.Any"/> and stands for every address of every family, so a
	/// rule against wildcards refuses it with <see cref="IPAddress.Any"/> and <see cref="IPAddress.IPv6Any"/>;
	/// <c>localhost</c> gives <see cref="IPAddress.Loopback"/> and stands for the loopback addresses of every family.
	/// </para>
	/// </value>
	public IPAddress? ResolvedAddress { get; init; }

	/// <summary>Gets where the connection came from, as the peer reports it.</summary>
	/// <value>Set for <see cref="SshForwardingOperation.Connect"/> where the protocol carries it. It is not proof of anything.</value>
	public SshForwardingEndpoint? Originator { get; init; }
}
