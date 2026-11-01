// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// Tests of the signatures that the vendor packages put on their platform descriptions, read through the registry of a host that added all four drivers: the source, the command and the priority of each, which is what the detector ranks by.
/// </summary>
/// <remarks>
/// The expected values are literals. The shared kernel-line fingerprint of Linux is below the priority at which a run ends, and the fingerprints that only one platform prints are at it, which is why a router that runs on Linux is reported as the router.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectionFingerprintTests
{
	/// <summary>
	/// Verifies, for each platform, the signatures of its description: Linux holds one signature on the reply to <c>uname -a</c> at 75; FRRouting, VyOS and SR Linux each hold a signature on the login text and one on the reply to <c>show version</c>, both at 99.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	/// <param name="expected">The signatures in order, each as the source, the command (empty for the login text) and the priority, separated by colons, the signatures separated by commas.</param>
	[Theory]
	[InlineData("linux", "Command:uname -a:75")]
	[InlineData("frr", "LoginText::90,Command:show version:90")]
	[InlineData("vyos", "LoginText::90,Command:show version:90")]
	[InlineData("nokia_srl", "LoginText::90,Command:show version:90")]
	public void Detection_OfThePlatformOfAVendorPackage_HoldsTheSourcesTheCommandsAndThePriorities(string platform, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf("linux,frr,vyos,nokia", out DeviceDriverRegistry registry);

		// Act
		bool described = registry.TryGetPlatform(platform, out PlatformDescriptor? description);

		// Assert
		Assert.True(described);
		Assert.Equal(expected, string.Join(',', description!.Detection.Select(static signature => $"{signature.Source}:{signature.Command}:{signature.Priority}")));
	}

	/// <summary>
	/// Verifies that a host that did not add a driver does not describe the platform of that driver, so that the detector has no signature of it: the registry of a host that added the Vyos driver alone describes VyOS and not Linux, FRRouting or SR Linux.
	/// </summary>
	[Fact]
	public void TryGetPlatform_ForAHostWithTheVyosDriverAlone_DescribesVyosAndNotTheOtherThreePlatforms()
	{
		// Arrange
		using ServiceProvider host = DetectionRig.HostOf("vyos", out DeviceDriverRegistry registry);

		// Act
		bool vyos = registry.TryGetPlatform("vyos", out PlatformDescriptor? _);
		bool linux = registry.TryGetPlatform("linux", out PlatformDescriptor? _);
		bool frr = registry.TryGetPlatform("frr", out PlatformDescriptor? _);
		bool nokia = registry.TryGetPlatform("nokia_srl", out PlatformDescriptor? _);

		// Assert
		Assert.True(vyos);
		Assert.False(linux);
		Assert.False(frr);
		Assert.False(nokia);
	}
}
