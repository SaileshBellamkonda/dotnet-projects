// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Names the steps of a safe configuration push, in the order they normally run.
/// </summary>
internal enum ConfigPushPhase
{
	/// <summary>Check whether the change is already in place or may be applied.</summary>
	Guard = 0,

	/// <summary>Read the device's configuration before the change.</summary>
	Backup = 1,

	/// <summary>Apply the configuration lines (without saving).</summary>
	Apply = 2,

	/// <summary>Check that the change took effect, repeating after a wait until the verification timeout.</summary>
	Verify = 3,

	/// <summary>Undo the change in a new session after verification failed.</summary>
	Rollback = 4,

	/// <summary>Persist the running configuration.</summary>
	Save = 5,

	/// <summary>The push is finished; the decision carries the outcome.</summary>
	Completed = 6,

	/// <summary>
	/// Read the device back after the commit of the change was not confirmed, to learn whether the change is in effect, repeating after
	/// a wait until the reconcile timeout.
	/// </summary>
	ReconcileApply = 7,

	/// <summary>
	/// Read the device back after the commit of the rollback was not confirmed, to learn whether the device is back in its pre-change
	/// state, repeating after a wait until the reconcile timeout.
	/// </summary>
	ReconcileRollback = 8,
}
