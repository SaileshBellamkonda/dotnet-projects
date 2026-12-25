// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// Who carries out an administration action.
/// </summary>
/// <remarks>
/// <para>
/// The library binds it to no authenticated identity: it takes the name as given. The caller of the interface is trusted
/// to say who it is, so the code of the host, or a transport of its own, authenticates the one it acts for first.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="Name">The name, which authorization is asked about and audit events carry.</param>
public sealed record SshAdminPrincipal(string Name);
