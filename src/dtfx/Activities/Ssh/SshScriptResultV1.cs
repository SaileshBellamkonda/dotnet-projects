// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Represents the result of executing a sequence of commands over SSH.
/// </summary>
/// <param name="Results">The per-command results, in execution order. Shorter than the request's command list when execution stopped early.</param>
/// <param name="LastExitStatus">The exit status of the last command that ran, or <see langword="null"/> if no command ran.</param>
/// <param name="Completed"><see langword="true"/> if every command in the request ran; <see langword="false"/> if execution stopped early after a failure.</param>
/// <param name="Duration">The total wall-clock time the sequence took to execute.</param>
/// <seealso cref="SshScriptRequestV1"/>
/// <seealso cref="SshCommandResultV1"/>
public record SshScriptResultV1(
	IReadOnlyList<SshCommandResultV1> Results,
	int? LastExitStatus = null,
	bool Completed = true,
	TimeSpan Duration = default
	) : BaseResult
{
	/// <summary>
	/// Determines whether every command in <see cref="Results"/> succeeded and the sequence ran to completion.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> if <see cref="Completed"/> is <see langword="true"/> and every result's exit status is
	/// exactly <c>0</c>; otherwise, <see langword="false"/>.
	/// </returns>
	public bool AllSucceeded() => Completed && Results.All(static result => result.ExitStatus == 0);
}
