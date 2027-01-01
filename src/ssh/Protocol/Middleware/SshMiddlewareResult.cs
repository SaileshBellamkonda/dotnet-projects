// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>
/// How one run of a pipeline ended.
/// </summary>
/// <param name="Outcome">Whether what follows the pipeline ran: <see cref="SshMiddlewareOutcome.Allowed"/> or <see cref="SshMiddlewareOutcome.Refused"/>.</param>
/// <param name="Middleware">The middleware that refused; <see langword="null"/> when the request is allowed.</param>
/// <param name="TimedOut">Whether the time limit refused the request.</param>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public readonly record struct SshMiddlewareResult(SshMiddlewareOutcome Outcome, string? Middleware = null, bool TimedOut = false);
