// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Identifies what the port-down orchestration did for one interface.
/// </summary>
/// <remarks>The value of <see cref="PortDownInterfaceResultV2.Outcome"/>.</remarks>
public enum PortDownOutcome
{
	/// <summary>
	/// The interface's state could not be classified (a diagnostics-only platform, output cut at the worker's limit, or output that matches none of the
	/// platform's state patterns), at the first read or at the last read of a remediation: a port that was never seen to be down is not reported as still down.
	/// </summary>
	Unverifiable = 0,

	/// <summary>The interface was up at the first read; nothing to diagnose or fix.</summary>
	AlreadyUp = 1,

	/// <summary><see cref="PortDownActions.Diagnose"/> ran and the interface stayed down; remediation did not run for it.</summary>
	Diagnosed = 2,

	/// <summary>The interface was administratively down (shut down on purpose, or found already shut down when a bounce began); remediation never touches it.</summary>
	SkippedAdminDown = 3,

	/// <summary>The built-in deny list, <see cref="PortDownInputV2.DenyPatterns"/>, or <see cref="PortDownInputV2.AllowPatterns"/> blocked remediation.</summary>
	SkippedByPolicy = 4,

	/// <summary>
	/// The platform's candidate configuration is shared between sessions (Junos) and
	/// <see cref="PortDownInputV2.AllowSharedCandidateCommit"/> was not set, so remediation was refused.
	/// </summary>
	SkippedRequiresOptIn = 5,

	/// <summary>The platform itself disabled the interface. It is reported, never cleared: the cause (for example a BPDU guard) would recur.</summary>
	ErrDisabled = 6,

	/// <summary>The device reported that the interface does not exist.</summary>
	NotFound = 7,

	/// <summary><see cref="PortDownInputV2.DryRun"/> was set: the commands remediation would send are reported and nothing was changed.</summary>
	Planned = 8,

	/// <summary>The interface came back up on its own during <see cref="PortDownInputV2.HoldDown"/>, before any bounce.</summary>
	RecoveredWithoutAction = 9,

	/// <summary>A bounce brought the interface back up and it stayed up through the stabilization check.</summary>
	Restored = 10,

	/// <summary>Every bounce attempt ran and the interface is still not up.</summary>
	StillDown = 11,

	/// <summary>A bounce brought the interface up, but it went back down before the stabilization check finished.</summary>
	Flapping = 12,

	/// <summary>The shutdown or no-shutdown push itself failed (the device rejected it, or its outcome could not be confirmed).</summary>
	RemediationFailed = 13,

	/// <summary>The interface was shut down and the no-shutdown push never succeeded, even after a guarded retry. An operator must review it.</summary>
	LeftShutdown = 14,

	/// <summary>The interface is another name for one earlier in <see cref="PortDownInputV2.Interfaces"/> (for example <c>Gi0/1</c> and <c>GigabitEthernet0/1</c>); it was not processed a second time.</summary>
	Duplicate = 15,
}
