// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Represents a request to execute a sequence of independent commands over a single SSH connection.
/// </summary>
/// <param name="Commands">The command lines to execute, in order.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// <b>Each element of <see cref="Commands"/> runs in its own SSH exec channel.</b> There is no shared shell state
/// between commands: <c>cd</c>, <c>export</c>, <c>set -e</c>, <c>&amp;&amp;</c>, heredocs, and <c>$?</c> do not carry
/// from one command to the next. This step exists to save the connection/authentication handshake and to collapse
/// many step executions into a single workflow history entry when the commands are genuinely independent (for
/// example, a fan of <c>systemctl is-active</c> health probes) and per-command exit status matters.
/// </para>
/// <para>
/// If genuine shell semantics are required, run a single command through
/// <see cref="ISshSteps.ExecuteCommandV1Async"/> that invokes a shell explicitly, for example
/// <c>bash -lc 'set -euo pipefail; cd /opt/app &amp;&amp; ./deploy.sh'</c>. For a real script file, upload it with
/// <see cref="ISftpSteps.UploadV1Async"/>, mark it executable and run it with
/// <see cref="ISshSteps.ExecuteCommandV1Async"/>, then clean up with a further command.
/// </para>
/// <para>
/// Every element of <see cref="Commands"/> is persisted verbatim in the workflow history. Never interpolate a
/// secret into a command; read secrets from the remote environment instead.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var request = new SshScriptRequestV1(
///     ["systemctl is-active nginx", "systemctl is-active postgresql"])
/// {
///     ContinueOnError = true,
/// };
/// </code>
/// </example>
/// <seealso cref="SshScriptResultV1"/>
/// <seealso cref="SshCommandRequestV1"/>
public record SshScriptRequestV1(IReadOnlyList<string> Commands, SshConnectionOverrideV1? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets or sets flags controlling output capture and non-zero-exit behavior, applied to every command.
	/// </summary>
	/// <value>An <see cref="SshRequestOptions"/> value. Defaults to <see cref="SshRequestOptions.None"/>.</value>
	public SshRequestOptions Options { get; init; } = SshRequestOptions.None;

	/// <summary>
	/// Gets or sets the maximum time to wait for each command to complete.
	/// </summary>
	/// <value>A <see cref="TimeSpan"/>, or <see langword="null"/> to use the configured default command timeout.</value>
	public TimeSpan? CommandTimeout { get; init; }

	/// <summary>
	/// Gets or sets whether execution continues after a command reports a non-zero exit status.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to run every command regardless of prior failures; <see langword="false"/> to stop
	/// after the first non-zero exit status. Defaults to <see langword="false"/> (fail-fast).
	/// </value>
	public bool ContinueOnError { get; init; }
}
