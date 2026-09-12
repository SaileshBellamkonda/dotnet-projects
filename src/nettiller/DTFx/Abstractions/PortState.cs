// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Classifies one interface's administrative and operational state.
/// </summary>
/// <remarks>
/// The port-down orchestration reads the state from the device's interface status output with the platform's own patterns. <see cref="Unknown"/> is the
/// safe answer whenever the output is ambiguous: it is never treated as <see cref="Up"/> and never as a down state, so the orchestration does not remediate
/// an interface it could not classify.
/// </remarks>
public enum PortState
{
	/// <summary>
	/// The state could not be classified: the output matches none of the platform's state patterns (a banner, the output of another
	/// command, a wording the platform's profile does not know), it matches both an up and a down pattern, the platform has no
	/// port-down status patterns (diagnostics-only), the device's output was cut at the worker's output limit, or the output was
	/// empty. An unknown state is never read as up and never as down.
	/// </summary>
	Unknown = 0,

	/// <summary>The interface is administratively up and the link (line protocol) is up.</summary>
	Up = 1,

	/// <summary>The interface is administratively up but the link is down.</summary>
	OperDown = 2,

	/// <summary>The interface was shut down (by an operator or an earlier run) and is administratively down.</summary>
	AdminDown = 3,

	/// <summary>
	/// The platform disabled the interface itself (for example a BPDU guard or port-security violation), distinct
	/// from an operator's shutdown.
	/// </summary>
	ErrDisabled = 4,

	/// <summary>The device reported that the interface does not exist.</summary>
	NotFound = 5,
}
