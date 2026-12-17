// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of the <see cref="NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME"/> orchestration.
/// </summary>
/// <param name="DeviceName">The <see cref="DeviceTargetV2.Name"/> of the device.</param>
/// <param name="Outcome">
/// <see cref="DeviceOutcome.Succeeded"/> when every interface was read and classified, whatever each interface's own
/// <see cref="PortDownInterfaceResultV2.Outcome"/> turned out to be (this includes <see cref="Unsupported"/>);
/// <see cref="DeviceOutcome.Failed"/> only when the device itself could not be inspected at all (its type could not be
/// resolved, or the status read failed).
/// </param>
/// <remarks>
/// <para>
/// The record describes the device as a whole (its resolved type and any device-level failure); what happened to each interface is in
/// <see cref="Interfaces"/>. A device whose type has no port-down profile is reported as <see cref="Unsupported"/> with no interface results.
/// </para>
/// <para>
/// Failure text on this record is short and bounded and never contains device output.
/// </para>
/// </remarks>
public sealed record PortDownResultV2(string DeviceName, DeviceOutcome Outcome) : BaseResult
{
	/// <summary>Gets or sets the device type the orchestration used.</summary>
	/// <value>The resolved device type key, or <see langword="null"/> when it could not be resolved.</value>
	public string? DeviceType { get; init; }

	/// <summary>Gets or sets whether <see cref="DeviceType"/> came from detection rather than <see cref="DeviceTargetV2.DeviceType"/>.</summary>
	public bool DeviceTypeDetected { get; init; }

	/// <summary>Gets or sets whether the resolved device type has no port-down profile, so nothing was inspected.</summary>
	public bool Unsupported { get; init; }

	/// <summary>Gets or sets the <see cref="DeviceErrorCodes"/> value describing a device-level failure.</summary>
	/// <value>A code for <see cref="DeviceOutcome.Failed"/>, otherwise <see langword="null"/>.</value>
	public string? ErrorCode { get; init; }

	/// <summary>Gets or sets a short, bounded description of a device-level failure. It never contains device output.</summary>
	/// <value>A message, or <see langword="null"/> when there was no failure.</value>
	public string? Error { get; init; }

	/// <summary>Gets or sets the per-interface results.</summary>
	/// <value>One entry per interface of <see cref="PortDownInputV2.Interfaces"/>, in the same order, or an empty list for a device-level failure or an unsupported device type.</value>
	public IReadOnlyList<PortDownInterfaceResultV2> Interfaces { get; init; } = [];
}
