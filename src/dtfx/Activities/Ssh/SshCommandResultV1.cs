// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Represents the result of executing a single command over SSH.
/// </summary>
/// <param name="Command">The command line that was executed.</param>
/// <param name="ExitStatus">The exit status reported by the remote process, or <see langword="null"/> if the channel closed via a signal instead of an exit status.</param>
/// <param name="Output">The captured standard output, or <see langword="null"/> if empty or not captured.</param>
/// <param name="Error">The captured standard error, or <see langword="null"/> if empty or not captured.</param>
/// <param name="ExitSignal">The signal name that terminated the remote process, or <see langword="null"/> if the process exited normally.</param>
/// <param name="OutputTruncated"><see langword="true"/> if <see cref="Output"/> was truncated to the configured maximum length.</param>
/// <param name="ErrorTruncated"><see langword="true"/> if <see cref="Error"/> was truncated to the configured maximum length.</param>
/// <param name="Duration">The wall-clock time the command took to execute.</param>
/// <remarks>
/// <see cref="ExitStatus"/> is nullable and that nullability is significant: a <see langword="null"/> value means
/// the server terminated the channel with a signal (see <see cref="ExitSignal"/>) rather than reporting an exit
/// status. Orchestrations must test <c>ExitStatus == 0</c> for success; testing <c>ExitStatus != 0</c> alone also
/// treats <see langword="null"/> as a failure, which is the intended interpretation but should be written
/// explicitly rather than relied upon implicitly.
/// </remarks>
/// <seealso cref="SshCommandRequestV1"/>
public record SshCommandResultV1(
	string Command,
	int? ExitStatus,
	string? Output = null,
	string? Error = null,
	string? ExitSignal = null,
	bool OutputTruncated = false,
	bool ErrorTruncated = false,
	TimeSpan Duration = default
	) : BaseResult
{
	/// <summary>
	/// Determines whether the command completed with a zero exit status.
	/// </summary>
	/// <returns><see langword="true"/> if <see cref="ExitStatus"/> is exactly <c>0</c>; otherwise, <see langword="false"/>.</returns>
	public bool IsSuccessExitStatus() => ExitStatus == 0;
}
