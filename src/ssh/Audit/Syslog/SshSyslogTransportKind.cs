// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// How messages reach the collector.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 5425 section 4; RFC 5426 section 3.
/// </para>
/// </remarks>
public enum SshSyslogTransportKind
{
	/// <summary>Over TLS.</summary>
	Tls = 0,

	/// <summary>One UDP datagram a message, unprotected, lost and reordered without notice.</summary>
	Udp = 1,
}
