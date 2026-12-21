// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Tests of the data of the lists that the library supplies: the device types they are keyed by (each one a key of the registry that holds every driver, a platform name and never an alias or a key with a protocol), the platforms that have none, the
/// platforms whose lists are marked unverified, that every list is valid and inside the default limits, and the commands of the lists that are written out in full.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultListsTests
{
	private static readonly string[] _deviceTypes =
	[
		"arista_eos",
		"cisco_asa",
		"cisco_ios",
		"cisco_nxos",
		"cisco_xr",
		"fortinet",
		"huawei",
		"huawei_vrpv8",
		"juniper_junos",
		"linux",
		"mikrotik_routeros",
		"nokia_srl",
		"paloalto_panos",
		"vyos",
	];

	private static KeyValuePair<string, DangerousCommandList> Entry(string deviceType) => Assert.Single(DefaultLists.All, entry => entry.Key == deviceType);

	private static string[] PlatformNamesOfTheRegistry() =>
		[
			.. AllDrivers.Registry.DeviceTypes
				.Select(static key => AllDrivers.Registry.TryGetPlatform(key, out PlatformDescriptor? platform) ? platform.Name : throw new InvalidOperationException("A key of the registry names no platform."))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

	/// <summary>
	/// Verifies that the library supplies a list for each of 14 device types, written out here, and for no other.
	/// </summary>
	[Fact]
	public void All_HoldsTheListOfEachOfTheFourteenDeviceTypes()
	{
		// Act
		string[] keys = [.. DefaultLists.All.Select(static entry => entry.Key)];

		// Assert
		Assert.Equal(_deviceTypes, keys);
	}

	/// <summary>
	/// Verifies that every key of the lists is a key of the registry that holds every driver, so a mistyped device type, which would be skipped without a word, cannot go unseen.
	/// </summary>
	[Fact]
	public void All_EveryKey_IsAKeyOfTheRegistryOfEveryDriver()
	{
		// Arrange
		IReadOnlyList<string> registryKeys = AllDrivers.Registry.DeviceTypes;

		// Act
		string[] missing = [.. DefaultLists.All.Select(static entry => entry.Key).Where(key => !registryKeys.Contains(key, StringComparer.Ordinal))];

		// Assert
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies that every key of the lists is the name of a platform and not an alias of one, because an alias is answered by the list of its platform and a second list under it would be the same slot, and that no key carries a protocol.
	/// </summary>
	[Fact]
	public void All_EveryKey_IsThePlatformNameAndNeverAnAliasOrAKeyWithAProtocol()
	{
		// Act
		string[] namesOfTheirPlatforms = [.. DefaultLists.All.Select(static entry => AllDrivers.Registry.TryGetPlatform(entry.Key, out PlatformDescriptor? platform) ? platform.Name : string.Empty)];

		// Assert
		Assert.Equal(_deviceTypes, namesOfTheirPlatforms);
		Assert.DoesNotContain(DefaultLists.All, static entry => entry.Key.EndsWith("_ssh", StringComparison.Ordinal) || entry.Key.EndsWith("_telnet", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the platforms of the registry that have no list are the one without a shell, which takes no command, the generic one, which stands for a device whose platform is not known, and FRR, whose driver talks to the routing shell and not to a shell of the host, and that the lists of the library are the lists of every other platform.
	/// </summary>
	[Fact]
	public void All_ThePlatformsWithoutAList_AreTheGenericTheFrrAndTheShellLessPlatform()
	{
		// Act
		string[] without = [.. PlatformNamesOfTheRegistry().Except(DefaultLists.All.Select(static entry => entry.Key), StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["endpoint_only", "frr", "generic"], without);
	}

	/// <summary>
	/// Verifies which lists are marked unverified and which are not: only the lists that an integration test checks against a real device of the platform (Linux, Nokia SR Linux and VyOS) are not marked, and the list of MikroTik RouterOS,
	/// which has a lab but no test of its list there, is marked like every other.
	/// </summary>
	[Fact]
	public void All_TheUnverifiedLists_AreThoseNotCheckedAgainstADevice()
	{
		// Act
		string[] unverified = [.. DefaultLists.All.Where(static entry => entry.Value.Unverified).Select(static entry => entry.Key)];
		string[] verified = [.. DefaultLists.All.Where(static entry => !entry.Value.Unverified).Select(static entry => entry.Key)];

		// Assert
		Assert.Equal(["arista_eos", "cisco_asa", "cisco_ios", "cisco_nxos", "cisco_xr", "fortinet", "huawei", "huawei_vrpv8", "juniper_junos", "mikrotik_routeros", "paloalto_panos"], unverified);
		Assert.Equal(["linux", "nokia_srl", "vyos"], verified);
	}

	/// <summary>
	/// Verifies that every list of the library is valid, is inside the default limits of the options (a command of 128 characters, 64 commands), holds a command only once, and is not empty.
	/// </summary>
	[Fact]
	public void All_EveryList_IsValidAndInsideTheDefaultLimits()
	{
		// Arrange
		DenyListsOptions defaults = new();

		// Act
		foreach (KeyValuePair<string, DangerousCommandList> entry in DefaultLists.All)
		{
			List<PlatformViolation> violations = [];
			entry.Value.Validate("Extensions[dangerous-commands]", violations);

			// Assert
			Assert.Empty(violations);
			Assert.NotEmpty(entry.Value.Commands);
			Assert.InRange(entry.Value.Commands.Count, 1, defaults.MaxPatternsPerList);
			Assert.All(entry.Value.Commands, command => Assert.InRange(command.Length, 1, defaults.MaxPatternLength));
			Assert.Equal(entry.Value.Commands.Count, entry.Value.Commands.Select(static command => command.ToUpperInvariant()).Distinct(StringComparer.Ordinal).Count());
		}
	}

	/// <summary>
	/// Verifies every list of the library in full, written out here as literals: the commands, in order, and whether the list is marked unverified, so that a command that is dropped, added or changed in any list is seen.
	/// </summary>
	[Fact]
	public void All_EveryList_IsExactlyTheOneWrittenOutHere()
	{
		// Arrange
		string[] expected =
		[
			"arista_eos|True|reload;write erase;erase startup-config",
			"cisco_asa|True|reload;write erase;clear configure all;format",
			"cisco_ios|True|reload;write erase;erase startup-config;erase nvram:;erase flash:;format;delete /force",
			"cisco_nxos|True|reload;write erase;format",
			"cisco_xr|True|reload;format",
			"fortinet|True|execute reboot;execute shutdown;execute factoryreset;execute formatlogdisk",
			"huawei|True|reboot;reset saved-configuration;format;delete /unreserved",
			"huawei_vrpv8|True|reboot;reset saved-configuration;format;delete /unreserved",
			"juniper_junos|True|request system zeroize;request system reboot;request system halt;request system power-off;load factory-default",
			"linux|False|reboot;poweroff;halt;shutdown;init 0;init 6;rm -rf /;rm -rf /*;mkfs;mkfs.ext4;mkfs.xfs;mkfs.btrfs;mkfs.vfat;systemctl reboot;systemctl poweroff;systemctl halt;telinit 0;telinit 6"
				+ ";sudo reboot;sudo poweroff;sudo halt;sudo shutdown;sudo init 0;sudo init 6;sudo rm -rf /;sudo rm -rf /*;sudo mkfs;sudo mkfs.ext4;sudo mkfs.xfs;sudo mkfs.btrfs;sudo mkfs.vfat"
				+ ";sudo systemctl reboot;sudo systemctl poweroff;sudo systemctl halt;sudo telinit 0;sudo telinit 6",
			"mikrotik_routeros|True|/system reset-configuration;system reset-configuration;/system reboot;system reboot;/system shutdown;system shutdown",
			"nokia_srl|False|tools platform chassis reboot",
			"paloalto_panos|True|request restart system;request shutdown system;request system private-data-reset",
			"vyos|False|reboot;poweroff;delete system image",
		];

		// Act
		string[] actual = [.. DefaultLists.All.Select(static entry => $"{entry.Key}|{entry.Value.Unverified}|{string.Join(';', entry.Value.Commands)}")];

		// Assert
		Assert.Equal(expected, actual);
	}

	/// <summary>
	/// Verifies that the list of Linux denies the destructive forms that the word boundary cannot reach by itself, each written out as a command of its own (a path that ends in a star, the formatters whose name has a file system after a dot), with
	/// and without <c>sudo</c> in front, the forms that it reaches by the boundary, and the commands that stop the host through the service manager or the init level (<c>systemctl reboot</c>, <c>telinit 0</c>), and that a command that only starts like one of them is allowed.
	/// </summary>
	/// <param name="command">The command as it is typed.</param>
	/// <param name="denied">Whether the list denies it.</param>
	[Theory]
	[InlineData("rm -rf /", true)]
	[InlineData("rm -rf / --no-preserve-root", true)]
	[InlineData("rm -rf /*", true)]
	[InlineData("rm -rf /* --no-preserve-root", true)]
	[InlineData("sudo rm -rf /*", true)]
	[InlineData("mkfs /dev/sda1", true)]
	[InlineData("mkfs.ext4 /dev/sda1", true)]
	[InlineData("mkfs.xfs -f /dev/sdb", true)]
	[InlineData("mkfs.btrfs /dev/sdc", true)]
	[InlineData("mkfs.vfat /dev/sdd", true)]
	[InlineData("sudo mkfs.ext4 /dev/sda1", true)]
	[InlineData("sudo mkfs.vfat /dev/sdd", true)]
	[InlineData("systemctl reboot", true)]
	[InlineData("systemctl poweroff --force", true)]
	[InlineData("systemctl halt", true)]
	[InlineData("telinit 0", true)]
	[InlineData("telinit 6", true)]
	[InlineData("sudo systemctl reboot", true)]
	[InlineData("sudo telinit 0", true)]
	[InlineData("systemctl status sshd", false)]
	[InlineData("systemctl rebooted", false)]
	[InlineData("telinit q", false)]
	[InlineData("rm -rf /tmp/x", false)]
	[InlineData("rm -rf /var/tmp/*", false)]
	[InlineData("rm -rf ./build", false)]
	[InlineData("mkfsx /dev/sda1", false)]
	[InlineData("mkfs.ext4", true)]
	public void All_TheLinuxList_DeniesTheDestructiveFormsThatTheBoundaryDoesNotReach(string command, bool denied)
	{
		// Act
		bool actual = Entry("linux").Value.Denies(command);

		// Assert
		Assert.Equal(denied, actual);
	}

	/// <summary>
	/// Verifies, as the record of what a list does not do, that a command is matched as text from its start: a shell separator, a path, a word in front of the command, a flag in another order and a formatter that no pattern names are not matched, so
	/// that the list of a shell platform is a guard against a slip of the hand and not a barrier.
	/// </summary>
	/// <param name="command">The command as it is typed.</param>
	[Theory]
	[InlineData("uptime; reboot")]
	[InlineData("uptime && reboot")]
	[InlineData("uptime | reboot")]
	[InlineData("/sbin/reboot")]
	[InlineData("systemctl --force reboot")]
	[InlineData("sudo -n reboot")]
	[InlineData("rm -fr /")]
	[InlineData("rm -r -f /")]
	[InlineData("mkfs.ext3 /dev/sda1")]
	[InlineData("dd if=/dev/zero of=/dev/sda")]
	public void All_TheLinuxList_DoesNotMatchACommandThatIsNotWrittenAsAPatternFromItsStart(string command)
	{
		// Act
		bool denied = Entry("linux").Value.Denies(command);

		// Assert
		Assert.False(denied);
	}

	/// <summary>
	/// Verifies that a list denies the command that stands for what the platform can lose, and allows the command that reads, for a command of each platform that is written out here.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="dangerous">A command the list denies.</param>
	/// <param name="harmless">A command that reads and that the list allows.</param>
	[Theory]
	[InlineData("arista_eos", "erase startup-config", "show version")]
	[InlineData("cisco_asa", "clear configure all", "show version")]
	[InlineData("cisco_ios", "reload in 5", "show version")]
	[InlineData("cisco_nxos", "write erase", "show version")]
	[InlineData("cisco_xr", "format harddisk:", "show version")]
	[InlineData("fortinet", "execute factoryreset", "get system status")]
	[InlineData("huawei", "reset saved-configuration", "display version")]
	[InlineData("huawei_vrpv8", "reboot", "display version")]
	[InlineData("juniper_junos", "request system zeroize", "show version")]
	[InlineData("linux", "sudo rm -rf /", "uname -r")]
	[InlineData("mikrotik_routeros", "/system reset-configuration", "/system resource print")]
	[InlineData("nokia_srl", "tools platform chassis reboot", "show version")]
	[InlineData("paloalto_panos", "request restart system", "show system info")]
	[InlineData("vyos", "delete system image", "show version")]
	public void All_EachList_DeniesItsDangerousCommandAndAllowsReading(string deviceType, string dangerous, string harmless)
	{
		// Arrange
		DangerousCommandList list = Entry(deviceType).Value;

		// Act
		bool[] denied = [list.Denies(dangerous), list.Denies(harmless)];

		// Assert
		Assert.Equal([true, false], denied);
	}
}
