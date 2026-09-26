// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Says what a step that a package contributes does to the device it addresses, for <see cref="DeviceStepRunner.RunAsync"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ChangesDevice"/> has no default, because the default would decide what a failure of the step means. A failure of a step that changes the device is reported with a token that says the
/// device may not be in the state it was in before (<see cref="NetTillerRollbackOutcome.Unknown"/>), unless the failure itself says that it left the device untouched; a failure of a step that does not change the
/// device carries no token, and the workflow that calls it does not look for one.
/// </para>
/// </remarks>
/// <seealso cref="DeviceStepRunner"/>
public sealed class DeviceStepRunOptions
{
	/// <summary>
	/// Gets or sets whether the step can change the configuration of the device.
	/// </summary>
	/// <value><see langword="true"/> when the step can change the device; <see langword="false"/> when it only reads from it. Required: it has no default.</value>
	public required bool ChangesDevice { get; init; }

	/// <summary>
	/// Gets or sets whether the step may send a commit.
	/// </summary>
	/// <value><see langword="true"/> when the step may send a commit; defaults to <see langword="false"/>.</value>
	/// <remarks>
	/// When the timeout elapses during a step that may have sent a commit, the commit may have been applied after the step was abandoned, so the failure is <c>CommitOutcomeUnknown</c> (not retriable) and
	/// not <c>Timeout</c>.
	/// </remarks>
	public bool CommitRequested { get; init; }

	/// <summary>
	/// Gets or sets the longest time the step may run.
	/// </summary>
	/// <value>
	/// A positive time of at most 24 hours, or <see langword="null"/> for <see cref="NetTillerStepOptions.StepTimeout"/> of the credential domain; defaults to <see langword="null"/>. The engine's own per-attempt timeout
	/// applies only when the calling workflow sets one, so this deadline is the bound that NetTiller puts on how long the step runs.
	/// </value>
	public TimeSpan? Timeout { get; init; }
}
