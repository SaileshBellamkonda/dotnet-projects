// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Characterization of the registry that a container with <c>AddNetTiller</c> alone resolves: it is built from the seeded driver model, and everything observable on it equals what the static default registry holds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BareContainerDriverRegistryTests
{
	/// <summary>
	/// Verifies, element by element, that the registry of a bare container holds what <see cref="DeviceDriverRegistry.Default"/> holds: the keys and aliases, for every key the driver class, the description (the names, the accepted
	/// login styles, the configuration family, the template platforms, the file-transfer platform, the extensions and the detection signatures), the file-transfer command sets, and no problem with an extension.
	/// </summary>
	[Fact]
	public void Registry_OfABareContainer_HoldsEverythingTheDefaultRegistryHolds()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry defaults = DeviceDriverRegistry.Default;

		// Act
		DeviceDriverRegistry seeded = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotSame(defaults, seeded);
		Assert.Equal(4, seeded.DeviceTypes.Count);
		Assert.Equal(defaults.DeviceTypes, seeded.DeviceTypes);
		Assert.Equal(["endpoint_only", "generic", "generic_termserver", "terminal_server"], seeded.DeviceTypes);
		Assert.DoesNotContain("huawei", seeded.DeviceTypes);
		Assert.DoesNotContain("huawei_vrp", seeded.DeviceTypes);
		Assert.DoesNotContain("huawei_vrpv8", seeded.DeviceTypes);
		Assert.DoesNotContain("linux", seeded.DeviceTypes);
		Assert.DoesNotContain("frr", seeded.DeviceTypes);
		Assert.DoesNotContain("frr", defaults.DeviceTypes);
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], key =>
		{
			Assert.DoesNotContain(key, seeded.DeviceTypes);
			Assert.DoesNotContain(key, defaults.DeviceTypes);
		});
		Assert.DoesNotContain("arista_eos", seeded.DeviceTypes);
		Assert.All((string[])["cisco_ios", "cisco_xe", "cisco_ioswlc", "cisco_xr", "cisco_nxos", "cisco_asa"], key =>
		{
			Assert.DoesNotContain(key, seeded.DeviceTypes);
			Assert.DoesNotContain(key, defaults.DeviceTypes);
		});
		foreach (string key in defaults.DeviceTypes)
		{
			Assert.Equal(defaults.Resolve(key).GetType(), seeded.Resolve(key).GetType());
			Assert.True(defaults.TryGetPlatform(key, out PlatformDescriptor? expected), key);
			Assert.True(seeded.TryGetPlatform(key, out PlatformDescriptor? actual), key);
			Assert.NotNull(expected);
			Assert.NotNull(actual);
			Assert.Equal(expected.Name, actual.Name);
			Assert.Equal(expected.Aliases, actual.Aliases);
			Assert.Equal(expected.AcceptedLogins, actual.AcceptedLogins);
			Assert.Equal(expected.ConfigFamily, actual.ConfigFamily);
			Assert.Equal(expected.TemplatePlatform, actual.TemplatePlatform);
			Assert.Equal(expected.TemplateFallbackPlatforms, actual.TemplateFallbackPlatforms);
			Assert.Equal(expected.FileTransferPlatform, actual.FileTransferPlatform);
			Assert.Equal(expected.SupportsMultipleChannels, actual.SupportsMultipleChannels);
			Assert.Equal(expected.Extensions.Keys.Order(StringComparer.Ordinal), actual.Extensions.Keys.Order(StringComparer.Ordinal));
			Assert.Equal(expected.Detection, actual.Detection);
			Assert.Equal(expected, actual);
			Assert.Equal(defaults.TryGetFileTransferCommandSet(expected.FileTransferPlatform, out _), seeded.TryGetFileTransferCommandSet(actual.FileTransferPlatform, out _));
		}

		Assert.False(seeded.TryGetFileTransferCommandSet("cisco_ios", out _));
		Assert.False(defaults.TryGetFileTransferCommandSet("cisco_ios", out _));
		Assert.False(seeded.TryGetFileTransferCommandSet("linux", out _));
		Assert.False(defaults.TryGetFileTransferCommandSet("linux", out _));

		Assert.False(seeded.TryGetFileTransferCommandSet("acme_files", out _));
		Assert.Empty(defaults.VerifyExtensions());
		Assert.Empty(seeded.VerifyExtensions());
	}
}
