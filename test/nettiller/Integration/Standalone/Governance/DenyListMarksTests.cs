// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The unverified marks of the deny lists as an application sees them: from the registry of a container that registers the lists the way an application does, the three lists that an integration test checks against a real
/// device (a real Linux server, Nokia SR Linux and VyOS) are not marked unverified and the eleven others keep the mark. The list of MikroTik RouterOS is one of the eleven: the platform has a lab, but no test checks its list there.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DenyListMarksTests
{
	private static readonly string[] _platformsCheckedAgainstADevice = ["linux", "nokia_srl", "vyos"];

	private static readonly string[] _platformsNotChecked = ["arista_eos", "cisco_asa", "cisco_ios", "cisco_nxos", "cisco_xr", "fortinet", "huawei", "huawei_vrpv8", "juniper_junos", "mikrotik_routeros", "paloalto_panos"];

	/// <summary>Builds a container the way an application does: the default drivers and the default deny lists, and the SSH transport pointed at the server when there is one.</summary>
	/// <param name="target">The server, or <see langword="null"/> for a container that is only read.</param>
	/// <returns>The service provider.</returns>
	internal static ServiceProvider Provider(SshTarget? target = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		INetTillerBuilder builder = services
			.AddNetTillerWithDefaultDrivers(options => target?.Apply(options))
			.ConfigureDrivers(static drivers => drivers.AddDangerousCommandLists());
		if (target is not null)
		{
			_ = builder.UseSshProtocol(target.ApplySsh);
		}

		return services.BuildServiceProvider();
	}

	/// <summary>Reads the list that is attached to a device type.</summary>
	/// <param name="registry">The registry of the container.</param>
	/// <param name="deviceType">The device type.</param>
	/// <returns>The list.</returns>
	/// <exception cref="InvalidOperationException">No list is attached to the device type.</exception>
	internal static DangerousCommandList ListOf(DeviceDriverRegistry registry, string deviceType) =>
		registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform) && platform.TryGetExtension(DangerousCommandList.KEY, out DangerousCommandList? list)
			? list
			: throw new InvalidOperationException($"No list of dangerous commands is attached to {deviceType}.");

	/// <summary>
	/// Verifies which lists carry the unverified mark: exactly the eleven that no test checks against a device, and none of the three that a test does, each written out here.
	/// </summary>
	[Fact]
	public void DefaultLists_OnlyTheListsNotCheckedAgainstADevice_KeepTheUnverifiedMark()
	{
		// Arrange
		using ServiceProvider provider = Provider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		string[] verified = [.. _platformsCheckedAgainstADevice.Where(deviceType => !ListOf(registry, deviceType).Unverified)];
		string[] unverified = [.. _platformsNotChecked.Where(deviceType => ListOf(registry, deviceType).Unverified)];

		// Assert
		Assert.Equal(["linux", "nokia_srl", "vyos"], verified);
		Assert.Equal(["arista_eos", "cisco_asa", "cisco_ios", "cisco_nxos", "cisco_xr", "fortinet", "huawei", "huawei_vrpv8", "juniper_junos", "mikrotik_routeros", "paloalto_panos"], unverified);
	}
}
