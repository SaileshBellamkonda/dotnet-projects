// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// What the open of a forwarded channel says.
/// </summary>
/// <param name="Target">
/// The place to connect to, or, for a connection a listener took, the place it was listening on.
/// </param>
/// <param name="Originator">Where the connection came from, as the sender reports it.</param>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 7.2.
/// </para>
/// </remarks>
public readonly record struct SshForwardingOpen(SshForwardingEndpoint Target, SshForwardingEndpoint Originator);
