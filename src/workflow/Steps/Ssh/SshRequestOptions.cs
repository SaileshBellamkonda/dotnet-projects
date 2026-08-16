// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Specifies flags that control SSH command execution and output-handling behaviors.
/// </summary>
/// <remarks>
/// <para>
/// Flags can be combined using bitwise operations for compound behaviors. Output-handling flags exist because
/// command output and workflow history share the same JSON serialization surface: standard output and standard
/// error are persisted verbatim in the step result unless suppressed, and remain in the workflow instance store
/// until purged.
/// </para>
/// </remarks>
/// <seealso href="https://learn.microsoft.com/dotnet/api/system.flagsattribute">System.FlagsAttribute</seealso>
[Flags]
public enum SshRequestOptions
{
	/// <summary>No special options; default behavior.</summary>
	None = 0,

	/// <summary>Do not capture standard output or standard error in the step result.</summary>
	SkipOutput = 1 << 1,

	/// <summary>
	/// When combined with <see cref="SkipOutput"/>, re-enables output capture for a command that exits with a
	/// non-zero status, so failure diagnostics are still available even though successful output is suppressed.
	/// </summary>
	OnErrorReturnOutput = 1 << 2,

	/// <summary>
	/// Raises a <see cref="StepFailureException"/> when the command's exit status is not zero, including when the
	/// exit status is <see langword="null"/> (the server closed the channel with a signal instead of an exit
	/// status).
	/// </summary>
	OnNonZeroExitRaiseException = 1 << 3,
}
