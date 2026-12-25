// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication;

/// <summary>
/// One question of a keyboard-interactive round.
/// </summary>
/// <param name="Text">The question. It is not empty.</param>
/// <param name="Echo">Whether the answer can be shown while it is typed. An answer that is not echoed is a secret.</param>
/// <remarks>
/// <para>
/// Specification: RFC 4256 sections 3.2 and 3.3.
/// </para>
/// </remarks>
public readonly record struct SshPrompt(string Text, bool Echo);
