// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// What a running key exchange method gets from a client connection.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 7; RFC 4462 section 2.1.
/// </para>
/// </remarks>
public interface ISshClientKeyExchangeContext : ISshKeyExchangeContext
{
	/// <summary>Gets the name of the server the client connects to.</summary>
	/// <value>As the caller gave it, for methods that authenticate the server by name.</value>
	string HostName { get; }
}
