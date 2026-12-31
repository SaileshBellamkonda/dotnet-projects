// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// A connection that passed admission, before it is recorded as accepted.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshConnectionMiddlewareContext : SshServerContext;
