// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Selects what a configuration push does after the change has been verified.
/// </summary>
/// <remarks>
/// <para>
/// Selected with <see cref="ConfigChangeV2.SaveMode"/>, which defaults to <see cref="Save"/>. The save runs only after the change has been applied and verified.
/// <see cref="Save"/> is strict, so a device type without a save command fails the push, whereas <see cref="SaveIfSupported"/> records that no save was possible and
/// <see cref="None"/> never saves. The right mode depends on the platform: those that persist through the commit alone need <see cref="None"/> or
/// <see cref="SaveIfSupported"/>, and those on which a commit does not persist across a reload need <see cref="Save"/> or <see cref="SaveIfSupported"/>. The member
/// documentation names the platforms.
/// </para>
/// </remarks>
public enum ConfigPushSaveMode
{
	/// <summary>
	/// Persist the running configuration (for example <c>write memory</c>) once verification passes, with a separate
	/// <c>NetTiller/Config/Save</c> call.
	/// </summary>
	/// <remarks>
	/// The push fails with <see cref="DeviceErrorCodes.UNSUPPORTED"/> when the device type has no save command, so a requested save is never skipped silently. Platforms that persist through the commit alone (IOS-XR,
	/// Junos, PAN-OS) have no save command, and the push is refused before its first line there: use <see cref="None"/> or <see cref="SaveIfSupported"/> with
	/// <see cref="ConfigChangeV2.CommitAfter"/>. Another device type without a save command fails after the change was applied and verified.
	/// </remarks>
	Save = 0,

	/// <summary>
	/// Leave the change in the running configuration only; a reload would discard it, unless a commit already persisted it.
	/// </summary>
	/// <remarks>
	/// With <see cref="ConfigChangeV2.CommitAfter"/> on IOS-XR, Junos, and PAN-OS this is the normal choice: the commit is what
	/// persists the change there. On VyOS, Huawei VRPv8, and Nokia SR Linux a commit does not persist the change across a reload, so use
	/// <see cref="Save"/> or <see cref="SaveIfSupported"/>.
	/// </remarks>
	None = 1,

	/// <summary>
	/// Try to persist the running configuration once verification passes, and accept a device type that has no save command.
	/// </summary>
	/// <remarks>
	/// For a fleet that mixes platforms with and without a save command. When the save fails with
	/// <see cref="DeviceErrorCodes.UNSUPPORTED"/>, the push still ends as <see cref="ConfigPushOutcome.Applied"/>, with
	/// <see cref="ConfigPushResultV2.Saved"/> <see langword="false"/> and <see cref="ConfigPushResultV2.SaveUnsupported"/>
	/// <see langword="true"/>, so the report says that no save was possible instead of hiding it. Any other save failure fails the push.
	/// Use it only when the commit of such a platform persists the change (IOS-XR, Junos, PAN-OS).
	/// </remarks>
	SaveIfSupported = 2,
}
