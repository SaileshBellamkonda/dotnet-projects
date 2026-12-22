// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// One encoded terminal mode.
/// </summary>
/// <param name="Opcode">The mode, 1 to 159.</param>
/// <param name="Value">Its argument.</param>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 8; RFC 8160 section 2.
/// </para>
/// </remarks>
public readonly record struct SshTerminalMode(byte Opcode, uint Value);
