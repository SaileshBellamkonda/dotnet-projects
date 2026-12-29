// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers.ProxyProtocol;

/// <summary>
/// Why a connection was refused while its PROXY protocol header was read.
/// </summary>
/// <remarks>
/// <para>
/// Specification: the PROXY protocol, <see href="https://www.haproxy.org/download/1.8/doc/proxy-protocol.txt"/>
/// section 2.
/// </para>
/// </remarks>
public enum SshProxyProtocolRefusal
{
	/// <summary>No reason was given.</summary>
	Unspecified = 0,

	/// <summary>The connection does not come from a trusted relay.</summary>
	UntrustedSource = 1,

	/// <summary>What arrived begins neither as a version 1 line nor with the version 2 signature.</summary>
	NoHeader = 2,

	/// <summary>A version 1 line does not have the form the protocol gives it.</summary>
	Malformed = 3,

	/// <summary>The stream ended inside the header.</summary>
	Incomplete = 4,

	/// <summary>A version 1 line has no end within 107 octets, or a version 2 header states more than the limit.</summary>
	TooLong = 5,

	/// <summary>A version 2 header names a command that is not assigned.</summary>
	UnknownCommand = 6,

	/// <summary>A version 2 header names an address family or a transport protocol that is not assigned.</summary>
	UnknownFamilyOrProtocol = 7,

	/// <summary>The checksum of a version 2 header does not match.</summary>
	ChecksumMismatch = 8,

	/// <summary>The header did not arrive in time.</summary>
	TimedOut = 9,
}
