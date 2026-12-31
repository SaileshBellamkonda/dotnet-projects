// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: the detection of the device type (<see cref="INetTillerClient.DetectDeviceTypeAsync"/>) for every platform that owns a transcript simulator, over a real SSH connection to an in-process SSH server whose
/// shell plays the platform.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedDetectionTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	/// <summary>
	/// Device types whose simulator cannot show what their signatures look for: <c>generic</c> has no signatures by design, the simulator of <c>huawei_vrpv8</c> prints the version text of VRP v5, and the
	/// simulator of <c>linux</c> answers <c>uname -sr</c> only while the signature reads <c>uname -a</c>. The scripted rows of those platforms are in <c>BuiltInDetectionTests</c>, which feeds each signature the text the platform prints.
	/// </summary>
	private static readonly HashSet<string> _withoutSimulatedSignatures = new(StringComparer.Ordinal) { "generic", "huawei_vrpv8", "linux" };

	/// <summary>Gets the registered primary device types that own a simulator whose output the signatures can read.</summary>
	/// <returns>The theory data.</returns>
	public static TheoryData<string> DetectableDeviceTypes() =>
		[.. DeviceScenarios.All
			.Where(static scenario => scenario.IsPrimary && AllDrivers.Registry.IsSupported(scenario.DeviceType) && !_withoutSimulatedSignatures.Contains(scenario.DeviceType))
			.Select(static scenario => scenario.DeviceType)];

	/// <summary>
	/// Verifies that the simulated platform is recognized when the caller names no device type, and that the best match is the platform and no other.
	/// </summary>
	/// <param name="deviceType">The registered SSH device type of the platform.</param>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(DetectableDeviceTypes), DisableDiscoveryEnumeration = true)]
	public async Task DetectDeviceTypeAsync_WithoutAHint_RecognizesThePlatformOverRealSsh(string deviceType)
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(deviceType, configure: static options => options.DeviceType = null, cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceTypeDetectionResult result = await rig.Client.DetectDeviceTypeAsync(rig.Target with { DeviceType = null }, cancellationToken: limit.Token);

		// Assert
		Assert.Equal(deviceType, result.BestMatch);
		Assert.False(result.IsTie);
	}

	/// <summary>
	/// Verifies that the same platform is recognized when the caller hints it, which sends the session setup of the platform first.
	/// </summary>
	/// <param name="deviceType">The registered SSH device type of the platform.</param>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(DetectableDeviceTypes), DisableDiscoveryEnumeration = true)]
	public async Task DetectDeviceTypeAsync_WithTheHint_RecognizesThePlatformOverRealSsh(string deviceType)
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(deviceType, cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceTypeDetectionResult result = await rig.Client.DetectDeviceTypeAsync(rig.Target, cancellationToken: limit.Token);

		// Assert
		Assert.Equal(deviceType, result.BestMatch);
	}
}
