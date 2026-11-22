// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Harness;

/// <summary>
/// The configuration model of a <see cref="FakeDevice"/>, mirroring the capabilities of the NetTiller drivers that the steps consult.
/// </summary>
internal enum FakePlatform
{
	/// <summary>Lines apply to the running configuration at once; there is a save command and no commit (Cisco IOS style).</summary>
	Classic = 0,

	/// <summary>Cisco IOS-XR: a commit is required, uncommitted lines are discarded when the session ends, and there is no save command.</summary>
	CiscoXr = 1,

	/// <summary>Juniper Junos: a commit is required, the candidate is shared and survives the session, and there is no save command.</summary>
	Junos = 2,

	/// <summary>Palo Alto PAN-OS: a commit is required, the candidate is shared and survives the session, and there is no save command.</summary>
	PanOs = 3,

	/// <summary>VyOS: a commit is required, uncommitted lines are discarded when the session ends, and a save command persists the configuration.</summary>
	VyOs = 4,

	/// <summary>Huawei VRPv8: a commit is required, uncommitted lines are discarded when the session ends, and a save command persists the configuration.</summary>
	HuaweiVrpV8 = 5,
}
