// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Automation;

/// <summary>
/// How the bytes of terminal output encode characters and C1 controls.
/// </summary>
/// <remarks>
/// <para>
/// Specification: Ecma-48 (5th edition) section 5.3, at
/// <see href="https://ecma-international.org/publications-and-standards/standards/ecma-48/"/>.
/// </para>
/// </remarks>
public enum SshTerminalEncoding
{
	/// <summary>UTF-8: characters are decoded first, then U+0080 to U+009F are C1 controls.</summary>
	Utf8 = 0,

	/// <summary>One byte for each character: the bytes 0x80 to 0x9F are C1 controls.</summary>
	EightBit = 1,
}
