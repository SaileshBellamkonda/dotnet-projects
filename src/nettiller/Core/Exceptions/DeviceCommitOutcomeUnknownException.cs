// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The commit command was sent and the caller cannot rely on the state of the device: either the device did not report the outcome of the
/// commit (the change may or may not have been applied), or the commit completed and a later step of the same call failed
/// (<see cref="CommitConfirmed"/>; the change is on the device).
/// </summary>
/// <remarks>
/// <para>
/// Raised by the commit path of every commit-capable driver when the device stops answering after the commit line was written: the
/// read timed out (see <see cref="ConfigOptions.CommitTimeout"/>) or the channel closed while waiting for the reply. It is raised as
/// well when a pattern that reads or judges the reply runs out of match time, although the device answered. A commit
/// that runs long on the device is indistinguishable from one that never started, and it can complete after the session is gone.
/// <see cref="CommitConfirmed"/> is <see langword="false"/> for these failures.
/// </para>
/// <para>
/// When <see cref="CommitConfirmed"/> is <see langword="true"/> the commit completed and a later step of the same send failed (leaving
/// configuration mode, saving, or reading the trailing prompt, because of a read timeout, a closed channel, or a mode failure). The change is on
/// the device: do not retry or roll it back blindly. The failure of that later step is the inner exception.
/// </para>
/// <para>
/// Never retry blindly. Repeating the commit can apply the change twice, re-arm the rollback timer of a confirmed commit
/// (<c>commit confirmed</c>), or start a second commit job on PAN-OS. Verify the state first, for example by reading the configuration
/// again and comparing its hash, and only then decide whether to send the change again. A timeout before the commit line is written,
/// such as one while entering configuration mode, stays a <see cref="DeviceReadTimeoutException"/>: the commit did not reach the device.
/// Configuration lines that a send wrote before it are on the device.
/// </para>
/// <para>
/// This type deliberately does not derive from <see cref="DeviceReadException"/>, so a caller that retries or rolls back on read
/// failures does not handle it as one. The message never contains device output or command text; the output received before
/// the failure is in <see cref="PartialOutput"/>, and the underlying read failure is the inner exception.
/// </para>
/// </remarks>
public class DeviceCommitOutcomeUnknownException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceCommitOutcomeUnknownException"/> class.</summary>
	public DeviceCommitOutcomeUnknownException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceCommitOutcomeUnknownException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceCommitOutcomeUnknownException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceCommitOutcomeUnknownException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceCommitOutcomeUnknownException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the output received before the device stopped answering, truncated by the engine.</summary>
	/// <value>Partial output, or <see langword="null"/> when the read failure carried none.</value>
	public string? PartialOutput { get; init; }

	/// <summary>Gets a value that indicates whether the commit itself was confirmed and only a later step failed.</summary>
	/// <value>
	/// <see langword="true"/> when the commit completed (the driver's commit returned successfully) and a later step of the same call failed,
	/// so the change is on the device; <see langword="false"/> when the outcome of the commit itself is unknown. The default is
	/// <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// Either way the state must be verified (for example by reading the configuration back) before anything is retried or rolled back.
	/// A confirmed commit that is retried blindly can apply the change twice or restart a commit.
	/// </remarks>
	public bool CommitConfirmed { get; init; }
}
