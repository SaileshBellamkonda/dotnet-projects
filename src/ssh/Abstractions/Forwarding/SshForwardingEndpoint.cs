// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// One end of a forwarding, as SSH names it.
/// </summary>
/// <param name="Address">
/// A host name, an address or, for a protocol of a consumer's own, whatever that protocol names a place by. In a
/// bind request the special values of RFC 4254 section 7.1 apply, such as the empty string for all addresses.
/// </param>
/// <param name="Port">The port; zero for a protocol without ports, and in a bind request to have one chosen.</param>
/// <remarks>
/// <para>
/// A name is passed on as it was given: nothing resolves it before a policy has seen it. An address from a peer is
/// untrusted text, and its control characters are escaped before it is shown or logged.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2.
/// </para>
/// </remarks>
public readonly record struct SshForwardingEndpoint(string Address, int Port);
