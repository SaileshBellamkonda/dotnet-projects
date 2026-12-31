// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>
/// A registered middleware, made.
/// </summary>
/// <param name="Name">Its audit name.</param>
/// <param name="Middleware">The instance.</param>
/// <param name="ByClass">Whether a pipeline builder registered it by its class.</param>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshMiddlewareRegistration(string Name, object Middleware, bool ByClass = false);
