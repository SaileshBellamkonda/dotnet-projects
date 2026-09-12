// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Specifies flags that control command execution, parsing, and output-handling behaviors for NetTiller command activities.
/// </summary>
/// <remarks>
/// <para>
/// Flags can be combined using bitwise operations for compound behaviors. Output-handling flags exist because device
/// output and DTFx orchestration history share the same JSON serialization surface: output is persisted verbatim in
/// the activity result unless suppressed, and remains in the orchestration instance store until purged.
/// </para>
/// <para>
/// A command is considered to have <em>failed</em> when the request's <c>ErrorPattern</c> matches its output
/// (<see cref="DeviceErrorCodes.COMMAND_REJECTED"/>) or when parsing was requested and did not succeed
/// (<see cref="DeviceErrorCodes.TEMPLATE_NOT_FOUND"/>; a template that did not match is <see cref="DeviceErrorCodes.PARSE_FAILED"/> for a command declared as reading and
/// <see cref="DeviceErrorCodes.PARSE_FAILED_AFTER_CHANGE"/> for any other).
/// </para>
/// </remarks>
/// <seealso cref="DeviceCommandRequestV2"/>
/// <seealso cref="DeviceCommandBatchRequestV2"/>
/// <seealso href="https://learn.microsoft.com/dotnet/api/system.flagsattribute">System.FlagsAttribute</seealso>
[Flags]
public enum DeviceCommandOptions
{
	/// <summary>No special options; default behavior.</summary>
	None = 0,

	/// <summary>Do not capture the raw command output in the activity result.</summary>
	SkipOutput = 1 << 1,

	/// <summary>
	/// When combined with <see cref="SkipOutput"/> or <see cref="ReturnParsedOnly"/>, re-enables raw output capture for
	/// a command that failed, so failure diagnostics are still available even though successful output is suppressed.
	/// </summary>
	OnErrorReturnOutput = 1 << 2,

	/// <summary>
	/// Raises a <see cref="DurableTaskFailureException"/> whose reason carries the failure's
	/// <c>[NT:Code]</c> prefix when a command fails, instead of returning a result that describes the failure.
	/// </summary>
	OnErrorRaiseException = 1 << 3,

	/// <summary>
	/// Parses the raw output into structured records inside the activity, using the worker's registered output parser
	/// and the device type's template.
	/// </summary>
	ParseOutput = 1 << 4,

	/// <summary>
	/// Implies <see cref="ParseOutput"/> and omits the raw output from the result when parsing succeeds, keeping the
	/// orchestration history small. When parsing fails the raw output follows the <see cref="SkipOutput"/> and
	/// <see cref="OnErrorReturnOutput"/> rules.
	/// </summary>
	ReturnParsedOnly = 1 << 5,
}
