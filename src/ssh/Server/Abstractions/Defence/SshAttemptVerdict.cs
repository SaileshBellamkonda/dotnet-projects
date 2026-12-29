// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Defence;

/// <summary>
/// Whether an attempt goes on, and how slowly.
/// </summary>
/// <param name="Allowed">Whether it goes on. The default value of the type refuses.</param>
/// <param name="Delay">How long the answer is held back.</param>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 4.
/// </para>
/// </remarks>
public readonly record struct SshAttemptVerdict(bool Allowed, TimeSpan Delay);
