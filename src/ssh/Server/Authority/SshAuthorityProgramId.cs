// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The name an authority gives a program it owns.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="Value">The number the authority issued.</param>
internal readonly record struct SshAuthorityProgramId(uint Value);
