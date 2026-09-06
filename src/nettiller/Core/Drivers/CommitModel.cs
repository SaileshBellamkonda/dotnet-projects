// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// When configuration lines take effect on a platform.
/// </summary>
public enum CommitModel
{
	/// <summary>The platform has no configuration mode at all (a generic terminal server): there is nothing to commit and nothing to configure.</summary>
	None = 0,

	/// <summary>Each accepted line takes effect when it is entered (IOS, EOS, NX-OS, FRR, Linux). There is no commit command, and a save, where one exists, only writes the running state to storage.</summary>
	Immediate = 1,

	/// <summary>Lines are collected in a candidate configuration that takes effect only when it is committed (IOS-XR, Junos, PAN-OS, VyOS, Nokia SR Linux, Huawei VRPv8).</summary>
	Candidate = 2,
}
