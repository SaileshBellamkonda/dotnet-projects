// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The theory data of the scripted device tests, narrowed to the device types that <see cref="AllDrivers.Registry"/> supports.
/// </summary>
/// <remarks>
/// The scenario catalogue (<see cref="DeviceScenarios"/>) lists every family that owns a simulator. The lists here follow the registry, so the row of a
/// family appears as soon as its driver is registered; until then the row would fail on <see cref="DeviceUnsupportedException"/>, which says nothing about the code under test. The goldens of a row that
/// is not listed are removed from <c>Oracle/Goldens.ndjson</c> (see <c>Oracle/README.md</c>): the package that registers the family restores them from git, because a row that runs without a golden fails a strict verify.
/// </remarks>
internal static class RegisteredScenarios
{
	/// <summary>Gets every registered device type of the catalogue, aliases included.</summary>
	/// <value>The theory data.</value>
	public static TheoryData<string> All => [.. DeviceScenarios.DeviceTypes.Where(IsRegistered)];

	/// <summary>Gets the registered primary device types, the ones that own a simulator (an alias resolves to the same driver).</summary>
	/// <value>The theory data.</value>
	public static TheoryData<string> Primary => [.. DeviceScenarios.All.Where(static scenario => scenario.IsPrimary && IsRegistered(scenario.DeviceType)).Select(static scenario => scenario.DeviceType)];

	/// <summary>Gets the registered primary device types that have an enable mode, or <c>sudo</c> on <c>linux</c>.</summary>
	/// <value>The theory data.</value>
	public static TheoryData<string> WithEnable => [.. DeviceScenarios.All.Where(static scenario => scenario.IsPrimary && scenario.HasEnable && IsRegistered(scenario.DeviceType)).Select(static scenario => scenario.DeviceType)];

	private static bool IsRegistered(string deviceType) => AllDrivers.Registry.IsSupported(deviceType);
}
