// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>Represents the outcome of <see cref="INetTillerClient.DetectDeviceTypeAsync"/>.</summary>
/// <param name="Candidates">Every device type that matched, most confident first; candidates of equal accuracy keep the order of their names. Empty when nothing matched.</param>
/// <param name="BestMatch">The device type of <see cref="Candidates"/>'s first entry, or <see langword="null"/> when <see cref="Candidates"/> is empty.</param>
/// <param name="BestAccuracy">The accuracy of <see cref="BestMatch"/>, or 0 when <see cref="Candidates"/> is empty.</param>
/// <remarks>
/// <para>
/// The device types are the names of the platforms in the <see cref="DeviceDriverRegistry"/> that detected them (a platform with aliases is named by its own name, for example <c>cisco_ios</c> for an IOS XE device),
/// so each of them can be used to connect.
/// </para>
/// <para>
/// When two platforms match with the same accuracy the result is a tie: <see cref="IsTie"/> is <see langword="true"/> and <see cref="BestMatch"/> is only the first of them. A caller that needs one answer asks for a
/// confirmation (a second command) or takes the device type from its inventory.
/// </para>
/// </remarks>
public sealed record DeviceTypeDetectionResult(IReadOnlyList<DeviceTypeMatch> Candidates, string? BestMatch, int BestAccuracy)
{
	/// <summary>Gets whether the best accuracy is shared by more than one candidate.</summary>
	/// <value><see langword="true"/> when the first two candidates have the same accuracy.</value>
	public bool IsTie => Candidates is { Count: > 1 } && Candidates[0].Accuracy == Candidates[1].Accuracy;
}
