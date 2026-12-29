// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Automation;

/// <summary>
/// What a completed script saw.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 5424 section 8.2.
/// </para>
/// </remarks>
public sealed class SshAutomationResult
{
	/// <summary>Gets the matched text of each step that waited.</summary>
	/// <value>In the order of the steps, with the control functions removed.</value>
	public IReadOnlyList<string> Matches { get; init; } = [];

	/// <summary>Gets what was received and sent.</summary>
	/// <value>
	/// With control characters escaped as <see cref="SshTerminalText.Escape"/> writes them, and without secret answers.
	/// </value>
	public string Transcript { get; init; } = string.Empty;
}
