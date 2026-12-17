// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request to commit a network device's candidate configuration, on platforms with a commit model.
/// </summary>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The input of the standalone commit activity (<see cref="INetTillerConfigActivities.CommitConfigV2Async"/>). A standalone commit is meaningful where the candidate
/// configuration outlives the session, as the shared candidate of Junos and PAN-OS. On a platform whose candidate belongs to the session and is discarded when it ends,
/// the activity fails with <see cref="DeviceErrorCodes.UNSUPPORTED"/>, because a new session has nothing to commit; use the configuration push with a commit there.
/// </para>
/// <para>
/// <see cref="Connection"/> can redirect the request to another host, port, or device type but never carries credentials (see <see cref="DeviceConnectionOverrideV2"/>).
/// </para>
/// </remarks>
/// <seealso cref="DeviceConfigCommitResultV2"/>
public sealed record DeviceConfigCommitRequestV2(DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets or sets a comment recorded with the commit.
	/// </summary>
	/// <value>A comment, or <see langword="null"/> for none.</value>
	public string? Comment { get; init; }

	/// <summary>
	/// Gets or sets the confirmed-commit timeout, in minutes.
	/// </summary>
	/// <value>
	/// The timeout in minutes, or <see langword="null"/> for an ordinary commit. Reserved: a non-<see langword="null"/>
	/// value currently fails with <see cref="DeviceErrorCodes.UNSUPPORTED"/>.
	/// </value>
	public int? ConfirmedCommitMinutes { get; init; }

	/// <summary>
	/// Gets or sets the maximum time to wait for the device to finish the commit.
	/// </summary>
	/// <value>
	/// A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> for the driver default (120 seconds). <see cref="TimeSpan.Zero"/>
	/// waits without a limit, leaving the worker's activity timeout as the only bound.
	/// </value>
	/// <remarks>
	/// When the device does not report the outcome in time, or a pattern that reads or judges its reply runs out of match time, the activity fails with <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>,
	/// not <see cref="DeviceErrorCodes.TIMEOUT"/>: the commit may still complete, so verify the device state before retrying.
	/// A negative value is rejected before a session is opened, with <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried), so nothing is sent.
	/// </remarks>
	public TimeSpan? CommitTimeout { get; init; }
}
