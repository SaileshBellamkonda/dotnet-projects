// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Says what an activity that a package contributes does to the device it addresses, for <see cref="DeviceActivityRunner.RunAsync"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ChangesDevice"/> has no default, because the default would decide what a failure of the activity means. A failure of an activity that changes the device is reported with a token that says the
/// device may not be in the state it was in before (<see cref="NetTillerRollbackOutcome.Unknown"/>), unless the failure itself says that it left the device untouched; a failure of an activity that does not change the
/// device carries no token, and the orchestration that calls it does not look for one.
/// </para>
/// </remarks>
/// <seealso cref="DeviceActivityRunner"/>
public sealed class DeviceActivityRunOptions
{
	/// <summary>
	/// Gets or sets whether the activity can change the configuration of the device.
	/// </summary>
	/// <value><see langword="true"/> when the activity can change the device; <see langword="false"/> when it only reads from it. Required: it has no default.</value>
	public required bool ChangesDevice { get; init; }

	/// <summary>
	/// Gets or sets whether the activity may send a commit.
	/// </summary>
	/// <value><see langword="true"/> when the activity may send a commit; defaults to <see langword="false"/>.</value>
	/// <remarks>
	/// When the timeout elapses during an activity that may have sent a commit, the commit may have been applied after the activity was abandoned, so the failure is <c>CommitOutcomeUnknown</c> (not retriable) and
	/// not <c>Timeout</c>.
	/// </remarks>
	public bool CommitRequested { get; init; }

	/// <summary>
	/// Gets or sets the longest time the activity may run.
	/// </summary>
	/// <value>
	/// A positive time of at most 24 hours, or <see langword="null"/> for <see cref="NetTillerActivityOptions.ActivityTimeout"/> of the credential domain; defaults to <see langword="null"/>. The Durable Task worker passes
	/// an activity no cancellation token, so this deadline is the only bound on how long the activity runs.
	/// </value>
	public TimeSpan? Timeout { get; init; }
}
