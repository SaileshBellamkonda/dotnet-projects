// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Tests of the signature data of the built-in platforms and of the rules a signature must keep: every platform that can be recognized has signatures, two platforms never share one, and the data of the
/// descriptor is checked.
/// </summary>
/// <remarks>The generic rules (a platform that can be recognized has signatures that compile, the generic platform has none, the descriptor validates) are scenarios of the driver contract suite, which these tests run for every built-in platform; what stays here is what only the built-in set has: which 15 platforms are recognized, that two never share a signature, and that Huawei VRP version 8 outranks VRP.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BuiltInDetectionTests
{
	private static IEnumerable<PlatformDescriptor> Platforms() =>
		AllDrivers.Registry.DeviceTypes
			.Select(static key => AllDrivers.Registry.TryGetPlatform(key, out PlatformDescriptor? platform) ? platform : throw new InvalidOperationException($"The driver registry holds no platform under '{key}'."))
			.DistinctBy(static platform => platform.Name)
			// A device without a shell is told apart by no command line.
			.Where(static platform => platform.AcceptedLogins.Count > 0);

	#region The platforms

	/// <summary>
	/// Verifies that every platform of the registry except the generic one carries at least one signature, so every default platform can be recognized, and that the generic platform carries none (it is what a device
	/// is when nothing else is known). The rule is the detection scenario of the driver contract suite; the 15 platforms that are recognized are the expectation that stays here.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task EveryDefaultPlatform_ExceptGeneric_CarriesSignatures()
	{
		// Arrange
		string[] expected =
		[
			"arista_eos", "cisco_asa", "cisco_ios", "cisco_nxos", "cisco_xr", "fortinet", "frr", "huawei", "huawei_vrpv8", "juniper_junos", "linux", "mikrotik_routeros", "nokia_srl", "paloalto_panos", "vyos",
		];
		ContractScenario<IDriverContractHarness> detection = DriverContractScenarios.Find("Detection_OfThePlatform_HasCompilingSignaturesUnlessItIsGeneric");

		// Act
		string[] withSignatures = [.. Platforms().Where(static platform => platform.Detection.Count > 0).Select(static platform => platform.Name).Order(StringComparer.Ordinal)];
		PlatformDescriptor generic = Platforms().Single(static platform => platform.Name == "generic");
		foreach (PlatformDescriptor platform in Platforms())
		{
			await using BuiltInDriverHarness harness = BuiltInDriverHarness.For(AllDrivers.Registry, platform.Name);
			await detection.RunAsync(harness, TestSessions.Token);
		}

		// Assert
		Assert.Equal(expected, withSignatures);
		Assert.Empty(generic.Detection);
	}

	/// <summary>
	/// Verifies that every platform with signatures has a device in the tests (and the other way round), so a platform that is added without a scripted device fails here.
	/// </summary>
	[Fact]
	public void EveryPlatformWithSignatures_HasADeviceInTheTests()
	{
		// Arrange
		string[] platforms = [.. Platforms().Where(static platform => platform.Detection.Count > 0).Select(static platform => platform.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] devices = [.. DetectionDevices.All.Select(static device => device.Platform).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(platforms, devices);
	}

	/// <summary>
	/// Verifies that no two platforms share a signature (the same source, command, pattern and options), which would report every device of one of them as a tie, and that a platform derived from another
	/// (Huawei VRP version 8) names its own.
	/// </summary>
	[Fact]
	public void NoTwoPlatforms_ShareASignature()
	{
		// Arrange
		List<(string Platform, DetectionSignature Signature)> all = [.. Platforms().SelectMany(static platform => platform.Detection.Select(signature => (platform.Name, signature)))];

		// Act
		string[] shared =
		[
			.. all
				.GroupBy(static item => (item.Signature.Source, item.Signature.Command, item.Signature.Pattern, item.Signature.Options))
				.Where(static group => group.Select(static item => item.Platform).Distinct().Count() > 1)
				.Select(static group => string.Join('/', group.Select(static item => item.Platform))),
		];

		// Assert
		Assert.Empty(shared);
	}

	/// <summary>
	/// Verifies that the platforms are registered under their own names, so a detected device type can be used to connect.
	/// </summary>
	[Fact]
	public void TheNameOfEveryPlatformWithSignatures_IsARegisteredDeviceType()
	{
		// Arrange / Act
		string[] unregistered = [.. Platforms().Where(static platform => platform.Detection.Count > 0).Select(static platform => platform.Name).Where(static name => !AllDrivers.Registry.IsSupported(name))];

		// Assert
		Assert.Empty(unregistered);
	}

	/// <summary>
	/// Verifies that Huawei VRP version 8 outranks the VRP platform it derives from, and that the two signatures are different.
	/// </summary>
	[Fact]
	public void HuaweiVrpV8_OutranksHuaweiVrp()
	{
		// Arrange
		DetectionSignature v8 = Platforms().Single(static platform => platform.Name == "huawei_vrpv8").Detection.Single();
		DetectionSignature vrp = Platforms().Single(static platform => platform.Name == "huawei").Detection.Single();

		// Act / Assert
		Assert.True(v8.Priority > vrp.Priority);
		Assert.NotEqual(v8.Pattern, vrp.Pattern);
		Assert.Equal(v8.Command, vrp.Command);
	}

	/// <summary>
	/// Verifies that the signature of RouterOS probes with exactly <c>/system resource print without-paging</c>: every read the driver generates uses <c>without-paging</c> on a <c>print</c> command, which a RouterOS 7.23.8
	/// router accepts on this listing (the same lines as without the option; the listing has about twenty lines, and a default terminal would page it at 24 rows).
	/// </summary>
	[Fact]
	public void MikroTik_Signatures_ProbeTheResourcePrintWithoutPaging()
	{
		// Arrange
		PlatformDescriptor mikrotik = Platforms().Single(static platform => platform.Name == "mikrotik_routeros");

		// Act
		string[] commands = [.. mikrotik.Detection.Where(static signature => signature.Source == DetectionSource.Command).Select(static signature => signature.Command).Distinct(StringComparer.Ordinal)];

		// Assert
		Assert.NotEmpty(commands);
		Assert.All(commands, static command => Assert.Equal("/system resource print without-paging", command));
	}

	/// <summary>
	/// Verifies that every signature of a command is one line, begins with a read-only verb, and that every signature on the login text sends nothing.
	/// </summary>
	[Fact]
	public void EverySignature_SendsAReadOnlyCommandOrNothing()
	{
		// Arrange
		string[] readOnly = ["show ", "display ", "get ", "uname ", "/system resource print"];
		IEnumerable<DetectionSignature> signatures = Platforms().SelectMany(static platform => platform.Detection);

		// Act / Assert
		foreach (DetectionSignature signature in signatures)
		{
			if (signature.Source == DetectionSource.Command)
			{
				Assert.Contains(readOnly, verb => signature.Command.StartsWith(verb, StringComparison.Ordinal));
				Assert.DoesNotContain('\n', signature.Command);
			}
			else
			{
				Assert.Empty(signature.Command);
			}
		}
	}

	#endregion

	#region The validation of a signature

	/// <summary>
	/// Verifies that the signatures of the built-in platforms are valid, and that a login-text signature and a priority of 90 are. That the built-in descriptors validate is the descriptor scenario of the driver
	/// contract suite.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Validate_WithValidSignatures_IsClean()
	{
		// Arrange
		PlatformDescriptor descriptor = VendorDescriptors.Linux() with
		{
			Detection =
			[
				new DetectionSignature { Command = "show version", Pattern = "x", Priority = 99 },
				new DetectionSignature { Source = DetectionSource.LoginText, Pattern = "Welcome", Priority = 1 },
			],
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		foreach (PlatformDescriptor platform in Platforms())
		{
			await using BuiltInDriverHarness harness = BuiltInDriverHarness.For(AllDrivers.Registry, platform.Name);
			await DriverContractScenarios.Find("Descriptor_Validated_ReportsNoViolation").RunAsync(harness, TestSessions.Token);
		}

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies, for every way a signature can be wrong, that the violation names the member and holds no part of the command or the pattern.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="command">The command.</param>
	/// <param name="pattern">The pattern.</param>
	/// <param name="priority">The priority.</param>
	/// <param name="path">The member that must be reported.</param>
	[Theory]
	[InlineData(DetectionSource.Command, "", "x", 50, "Detection[0].Command")]
	[InlineData(DetectionSource.Command, "show version\nreload", "x", 50, "Detection[0].Command")]
	[InlineData(DetectionSource.LoginText, "show version", "x", 50, "Detection[0].Command")]
	[InlineData((DetectionSource)7, "", "x", 50, "Detection[0].Source")]
	[InlineData(DetectionSource.Command, "show version", "(", 50, "Detection[0].Pattern")]
	[InlineData(DetectionSource.Command, "show version", "", 50, "Detection[0].Pattern")]
	[InlineData(DetectionSource.Command, "show version", "x", 100, "Detection[0].Priority")]
	[InlineData(DetectionSource.Command, "show version", "x", 0, "Detection[0].Priority")]
	public void Validate_WithAnInvalidSignature_ReportsItsMember(DetectionSource source, string command, string pattern, int priority, string path)
	{
		// Arrange
		PlatformDescriptor descriptor = VendorDescriptors.Linux() with { Detection = [new DetectionSignature { Source = source, Command = command, Pattern = pattern, Priority = priority }] };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Contains(violations, violation => violation.Path == path);
		Assert.All(violations, violation => Assert.DoesNotContain("reload", violation.Message, StringComparison.Ordinal));
	}

	#endregion

	#region The options

	/// <summary>
	/// Verifies the defaults of the detection options and that a value outside its bounds is refused.
	/// </summary>
	[Fact]
	public void DeviceTypeDetectionOptions_HaveBoundedDefaultsAndRefuseValuesOutsideTheirBounds()
	{
		// Arrange
		DeviceTypeDetectionOptions options = new();

		// Act / Assert
		Assert.Equal(TimeSpan.FromMilliseconds(500), options.QuietPeriod);
		Assert.Equal(TimeSpan.FromSeconds(10), options.ProbeTimeout);
		Assert.Equal(TimeSpan.FromSeconds(60), options.TotalTimeout);
		Assert.Equal(65_536, options.MaxProbeOutputLength);
		Assert.Equal(90, options.EarlyStopAccuracy);
		Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceTypeDetectionOptions { QuietPeriod = TimeSpan.FromSeconds(-1) });
		Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceTypeDetectionOptions { ProbeTimeout = TimeSpan.FromSeconds(-1) });
		Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceTypeDetectionOptions { TotalTimeout = TimeSpan.Zero });
		Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceTypeDetectionOptions { MaxProbeOutputLength = 1023 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceTypeDetectionOptions { EarlyStopAccuracy = 0 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceTypeDetectionOptions { EarlyStopAccuracy = 100 });
		Assert.Null(new DeviceTypeDetectionOptions { QuietPeriod = null }.QuietPeriod);
	}

	#endregion
}
