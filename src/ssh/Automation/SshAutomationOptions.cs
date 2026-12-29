// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Automation;

/// <summary>
/// The limits and the encoding of automation.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshAutomationOptions
{
	/// <summary>Gets or sets how long a step waits.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the most output held that no step has matched.</summary>
	/// <value>In bytes; 64 KiB by default.</value>
	public int BufferLimit { get; set; } = 64 * 1024;

	/// <summary>Gets or sets how long one match of a pattern may take.</summary>
	/// <value>1 second by default.</value>
	public TimeSpan MatchTimeout { get; set; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets or sets how the output encodes characters.</summary>
	/// <value><see cref="SshTerminalEncoding.Utf8"/> by default.</value>
	public SshTerminalEncoding Encoding { get; set; }
}
