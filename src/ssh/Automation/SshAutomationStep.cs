// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Automation;

/// <summary>
/// One step of a script: wait for output, then send. Either part can be left out.
/// </summary>
/// <remarks>
/// <para>
/// Output is matched as text with the control functions removed. A step that waits matches only output that arrived
/// after the last send of the script, so a prompt that is shown before its command was sent does not count. A secret is
/// sent once: when the text its step waited for shows again before the script goes on, the script fails.
/// </para>
/// <para>
/// Specification: Ecma-48 (5th edition) section 5.4, at
/// <see href="https://ecma-international.org/publications-and-standards/standards/ecma-48/"/>.
/// </para>
/// </remarks>
public sealed class SshAutomationStep
{
	/// <summary>Gets the text to wait for.</summary>
	/// <value>Matched as it is; <see langword="null"/> when the step does not wait, or waits for a pattern.</value>
	public string? ExpectText { get; init; }

	/// <summary>Gets the regular expression to wait for.</summary>
	/// <value>
	/// Matched with the match time limit of the settings; <see langword="null"/> when the step does not wait, or waits
	/// for a text.
	/// </value>
	public string? ExpectPattern { get; init; }

	/// <summary>Gets which output is matched.</summary>
	/// <value><see cref="SshAutomationSource.Output"/> by default.</value>
	public SshAutomationSource Source { get; init; }

	/// <summary>Gets what is sent once the wait succeeded.</summary>
	/// <value>Sent as UTF-8 exactly, so it holds its own line end; <see langword="null"/> sends nothing.</value>
	public string? Send { get; init; }

	/// <summary>Gets whether what is sent is a secret.</summary>
	/// <value><see langword="true"/> keeps it out of logs, transcripts and errors.</value>
	public bool Secret { get; init; }

	/// <summary>Gets the time limit of the wait.</summary>
	/// <value><see langword="null"/> takes the one of the settings.</value>
	public TimeSpan? Timeout { get; init; }
}
