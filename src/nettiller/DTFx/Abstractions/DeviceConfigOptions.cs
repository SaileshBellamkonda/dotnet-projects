// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Specifies flags that control configuration pushes and output-handling behaviors for NetTiller configuration activities.
/// </summary>
/// <remarks>
/// <para>
/// Flags can be combined using bitwise operations for compound behaviors. The output-handling flags mirror
/// <see cref="DeviceCommandOptions"/>: device output is persisted verbatim in the DTFx orchestration history unless
/// suppressed.
/// </para>
/// </remarks>
/// <seealso cref="DeviceConfigRequestV2"/>
/// <seealso href="https://learn.microsoft.com/dotnet/api/system.flagsattribute">System.FlagsAttribute</seealso>
[Flags]
public enum DeviceConfigOptions
{
	/// <summary>No special options; default behavior.</summary>
	None = 0,

	/// <summary>Do not capture the device output in the activity result.</summary>
	SkipOutput = 1 << 1,

	/// <summary>
	/// When combined with <see cref="SkipOutput"/>, re-enables output capture for a push that the device rejected, so
	/// failure diagnostics are still available even though successful output is suppressed.
	/// </summary>
	OnErrorReturnOutput = 1 << 2,

	/// <summary>
	/// Raises a <see cref="DurableTaskFailureException"/> with the <see cref="DeviceErrorCodes.CONFIG_REJECTED"/> code when
	/// the device rejects a configuration line, instead of returning a result whose
	/// <see cref="DeviceConfigResultV2.ErrorDetected"/> is <see langword="true"/>.
	/// </summary>
	OnErrorRaiseException = 1 << 3,

	/// <summary>Saves the configuration to persistent storage after a successful push.</summary>
	SaveAfter = 1 << 4,

	/// <summary>Commits the candidate configuration after a successful push, on platforms with a commit model.</summary>
	CommitAfter = 1 << 5,

	/// <summary>Leaves the session in configuration mode after the push instead of exiting it.</summary>
	StayInConfigMode = 1 << 6,

	/// <summary>
	/// Discards the candidate configuration when a line is rejected, on platforms whose candidate is shared between sessions (Junos, PAN-OS), so the
	/// lines accepted before the rejected one do not stay pending for the next commit of anyone.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Opt-in: without it Core still discards the lines of a push that commits on Junos and PAN-OS (<c>ConfigOptions.AutomaticRollback</c>), with or without
	/// <see cref="DeviceConfigRequestV2.RollbackCommands"/>, but only after a rejected line, a refusal of the write gate or a refused commit, and only where the host left the automatic rollback on for the driver, the
	/// request does not set <see cref="StayInConfigMode"/>, no line is a commit command and the candidate was clean before the send. After any other failure (a read timeout, a lost prompt, a closed connection, a
	/// cancellation) the lines stay pending. This flag is the strict form, which refuses a push on a candidate that already holds changes. It is refused before a session is opened, with <see cref="DeviceErrorCodes.UNSUPPORTED"/>, unless the push has
	/// <see cref="CommitAfter"/> and not <see cref="StayInConfigMode"/>, the request names an <see cref="DeviceConfigRequestV2.ErrorPattern"/> (a rejected line is detected only
	/// through it, and the worker does not fall back to a default pattern of the driver for a discard), and the device type can discard its candidate. Platforms with a private candidate (IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux) discard it when the session leaves configuration
	/// mode and platforms without a commit model have none, so they refuse it.
	/// </para>
	/// <para>
	/// The worker reads the candidate before the first line and refuses the push (<see cref="DeviceErrorCodes.UNSUPPORTED"/>, before any line was written) when it already
	/// holds uncommitted changes, so another administrator's pending lines are never discarded. After a rejected line or a refused commit it discards the candidate and confirms that it is clean again; then
	/// <see cref="DeviceConfigResultV2.RetainedLineCount"/> is <c>0</c>, no inverse-line rollback is run (the device holds none of the lines), and a failure the activity raises has neither
	/// a <c>[NT:Partial=Yes]</c> nor a rollback token. A discard that could not be confirmed is reported as any other rejection with earlier lines
	/// (<see cref="DeviceConfigResultV2.RetainedLineCount"/> is the number of lines that came before the rejected one, which may still be pending),
	/// and a discard that failed midway leaves what the device holds unknown (<see cref="DeviceConfigResultV2.RetainedLineCount"/> is <see langword="null"/>, no rollback runs, and the change is
	/// flagged as possibly partial). A timeout, a lost prompt, a closed connection and a commit whose outcome is unknown never discard anything. No rollback line of the request is sent with this flag, whatever became of the discard.
	/// The commands that read and discard the candidate are unverified against real devices. The push orchestrations do not set this flag. A worker that predates the flag ignores it (the
	/// bit is unknown to it), so the candidate is left as it was.
	/// </para>
	/// </remarks>
	DiscardCandidateOnError = 1 << 7,

	/// <summary>
	/// Turns off Core's per-platform default configuration-error pattern for this push, so a rejected line is detected only when the request names its own
	/// <see cref="DeviceConfigRequestV2.ErrorPattern"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Core's built-in drivers supply a default detection pattern for most platforms (four families whose replies cannot be bound reliably still have none: <c>linux</c>,
	/// <c>generic</c>, <c>generic_termserver</c>, <c>terminal_server</c>), and the DTFx configuration activities use it whenever <see cref="DeviceConfigRequestV2.ErrorPattern"/>
	/// is not set, on both the push and its in-session rollback. Set this flag to opt out (a rejected line is only detected through a pattern the
	/// request names). On those four families the flag, or a pattern of the request, is required: a request with lines and neither is refused as <see cref="DeviceErrorCodes.UNSUPPORTED"/> before a line is sent. It has no effect when <see cref="DeviceConfigRequestV2.ErrorPattern"/> is set: the request's own pattern always wins. It does not relax
	/// <see cref="DiscardCandidateOnError"/>, which still requires the request's own pattern regardless of this flag. A worker that predates the flag ignores it (the bit is unknown to
	/// it), which restores the platform default for that worker.
	/// </para>
	/// </remarks>
	NoDefaultErrorPattern = 1 << 8,
}
