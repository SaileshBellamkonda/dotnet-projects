// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Automation;

/// <summary>
/// What a part of terminal output is.
/// </summary>
/// <remarks>
/// <para>
/// Specification: Ecma-48 (5th edition) sections 5.3, 5.4 and 5.6, at
/// <see href="https://ecma-international.org/publications-and-standards/standards/ecma-48/"/>.
/// </para>
/// </remarks>
public enum SshTerminalTokenKind
{
	/// <summary>Nothing.</summary>
	None = 0,

	/// <summary>Text, with the line controls such as CR and LF.</summary>
	Text = 1,

	/// <summary>A control sequence, which starts with CSI.</summary>
	ControlSequence = 2,

	/// <summary>A control string: APC, DCS, OSC, PM or SOS.</summary>
	ControlString = 3,

	/// <summary>Another control function.</summary>
	Control = 4,
}
