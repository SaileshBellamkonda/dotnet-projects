// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Characterization of the driver model as it starts: the registry that an untouched model builds is the registry of the library, key for key, and the one built-in driver is in a group of its own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverModelSeedTests
{
	/// <summary>
	/// Verifies that the registry an untouched model builds has the same keys, the same driver class and the same login styles for every key as <see cref="DeviceDriverRegistry.Default"/>, the same descriptions, and the
	/// same command sets: the keys of the built-in registry (3 base device types, none that carries a protocol) survive the move into the model.
	/// </summary>
	[Fact]
	public void Build_OfTheUntouchedModel_HoldsTheKeysAndTheDriversOfTheDefaultRegistry()
	{
		// Arrange
		DeviceDriverRegistry defaults = DeviceDriverRegistry.Default;

		// Act
		DeviceDriverRegistry built = DriverModel.CreateDefault().Build();

		// Assert
		Assert.Equal(defaults.DeviceTypes, built.DeviceTypes);
		Assert.NotEmpty(built.DeviceTypes);
		foreach (string key in defaults.DeviceTypes)
		{
			Assert.Equal(defaults.Resolve(key).GetType(), built.Resolve(key).GetType());
			Assert.Equal(defaults.Resolve(key).Platform.AcceptedLogins, built.Resolve(key).Platform.AcceptedLogins);
			Assert.Equal(DriverScopes.Read(defaults, key).Name, DriverScopes.Read(built, key).Name);
		}

		Assert.Equal(4, built.DeviceTypes.Count);
		Assert.DoesNotContain(built.DeviceTypes, static key => key.EndsWith("_telnet", StringComparison.Ordinal) || key.EndsWith("_ssh", StringComparison.Ordinal));
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], built.Resolve("terminal_server").Platform.AcceptedLogins);
		Assert.False(built.IsSupported("huawei"));
		Assert.False(built.IsSupported("linux"));
		Assert.False(built.IsSupported("frr"));
		Assert.False(defaults.IsSupported("frr"));
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], key =>
		{
			Assert.False(built.IsSupported(key), key);
			Assert.False(defaults.IsSupported(key), key);
		});
		Assert.False(built.IsSupported("arista_eos"));
		Assert.All((string[])["cisco_ios", "cisco_xe", "cisco_ioswlc", "cisco_xr", "cisco_nxos", "cisco_asa"], key =>
		{
			Assert.False(built.IsSupported(key), key);
			Assert.False(defaults.IsSupported(key), key);
		});
		Assert.False(built.IsSupported("huawei_vrp_telnet"));
		Assert.False(built.IsSupported("juniper_telnet"));
		Assert.True(built.IsSupported("terminal_server"));
		Assert.False(built.IsSupported("terminal_server_ssh"));
		Assert.False(built.TryGetFileTransferCommandSet("cisco_ios", out _));
		Assert.False(defaults.TryGetFileTransferCommandSet("cisco_ios", out _));
		Assert.False(built.TryGetFileTransferCommandSet("linux", out _));
		Assert.False(defaults.TryGetFileTransferCommandSet("linux", out _));
	}

	/// <summary>
	/// Verifies the group of the built-in driver: the generic driver, which serves the terminal servers too, is the only one, it is in the group of its own and it is protected. The groups of the vendor packages are not in the model.
	/// </summary>
	[Fact]
	public void Drivers_OfTheDefaultModel_AreTheTwoOfTheLibraryInTheirGroupsAndTheGenericOneIsProtected()
	{
		// Arrange
		Dictionary<string, string> expected = new(StringComparer.Ordinal)
		{
			["generic"] = "Generic",
			["endpoint_only"] = "EndpointOnly",
		};

		// Act
		DriverModel model = DriverModel.CreateDefault();

		// Assert
		Assert.Equal(expected, model.Drivers.ToDictionary(static entry => entry.Name, static entry => entry.Definition.Group, StringComparer.Ordinal));
		Assert.Equal(["generic"], model.Drivers.Where(static entry => entry.IsProtected).Select(static entry => entry.Name));
		Assert.All(model.Drivers, static entry => Assert.Equal("GoldBull.NetTiller.Core", entry.Owner));
		Assert.Empty(model.CommandSets);
	}

	/// <summary>
	/// Verifies that every built-in group name is a valid name for the feature log, so that removing a group records.
	/// </summary>
	[Fact]
	public void Groups_OfTheDefaultModel_AreValidFeatureNames()
	{
		// Arrange and Act
		string[] groups = [.. DriverModel.CreateDefault().Drivers.Select(static entry => entry.Definition.Group).Distinct(StringComparer.Ordinal)];

		// Assert
		Assert.All(groups, static group => Assert.True(FeatureNames.IsValidName(group), group));
		Assert.Equal(["Generic", "EndpointOnly"], groups);
	}
}
