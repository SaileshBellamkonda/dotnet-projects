// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Profiles.Port.BuiltIn;

/// <summary>
/// Tests of the port-state profiles that the platforms of the vendor packages carry on their descriptions: which platforms have one, how the keys of a platform share it, the facts that the Port/Down flow relies on, the flags that the reader
/// derives from the commit model of each platform, and the suite checks (single-line, read-only, interface-scoped diagnostics) that the rules of the profile leave to the tests of the platforms.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorPortStateProfileTests
{
	// The platforms of the vendor packages: their profile is carried on the description of the platform.
	private static readonly string[] _keysThatCarryTheirProfile = ["mikrotik_routeros", "nokia_srl", "paloalto_panos", "juniper_junos", "fortinet", "huawei", "huawei_vrpv8", "linux", "frr", "vyos", "arista_eos", "cisco_ios", "cisco_nxos", "cisco_xr", "cisco_asa"];

	private static readonly string[] _keysWithAProfile =
	[
		"cisco_ios", "cisco_xe", "cisco_nxos", "cisco_xr", "cisco_asa", "arista_eos", "juniper", "juniper_junos", "paloalto_panos", "fortinet",
		"huawei", "huawei_vrp", "huawei_vrpv8", "vyos", "vyatta_vyos", "brocade_vyos", "linux", "frr", "nokia_srl", "mikrotik_routeros",
	];

	// The verbs a diagnostic command starts with. Several are dual-use (ip, ethtool, diagnose), so the verb alone does not make a command read-only.
	private static readonly string[] _readOnlyVerbs = ["show ", "display ", "get ", "diagnose ", "ip ", "ethtool ", "info ", "/interface print "];

	// The shapes that make a command with a read-only verb change a device, write a file or run a second command. The ethtool flags are case-sensitive (-S reads the statistics, -s writes the settings).
	private static readonly Regex[] _forbiddenShapes =
	[
		// ip: an object is changed by set, add, del and the like, and a link by up and down (ip link show and ip -s link show read).
		new(@"^ip\s.*\b(?:set|add|del|delete|change|replace|flush|append|up|down)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)),

		// ethtool: -s settings, -E eeprom, -f flash, -A pause, -K features, -C coalesce, -G ring, -L channels, -N and -U flow rules, -X hash, -t self-test, -p identify, -r renegotiate, -W dump flag, -R reset.
		new(@"^ethtool\s+(?:-[sEfAKCGLNUXtprWR]\b|--(?:change|set|flash|identify|test|negotiate|reset|features|offload|pause|coalesce)\b)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),

		// diagnose (FortiOS): the verbs that end a process, clear counters, reset hardware or switch a debug on.
		new(@"^diagnose\s.*\b(?:kill|reset|clear|restart|flush|delete|set|enable|disable|start|stop|reboot)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)),

		// A pipe to a filter reads (include, match, grep, last); a pipe that stores or runs the output does not.
		new(@"\|\s*(?:redirect|append|tee|save|write|copy|exec|run|python|bash|sh)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)),

		// A redirection, a second command or a command substitution.
		new(@"[;&<>`]|\$\(", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),
	];

	private static readonly string[][] _sharedProfiles =
	[
		["cisco_ios", "cisco_xe"],
		["juniper", "juniper_junos"],
		["huawei", "huawei_vrp", "huawei_vrpv8"],
		["vyos", "vyatta_vyos", "brocade_vyos"],
	];

	/// <summary>Gets the 20 device type keys that have a port-state profile.</summary>
	/// <value>The keys.</value>
	public static TheoryData<string> KeysWithAProfile => [.. _keysWithAProfile];

	/// <summary>
	/// Verifies that every profile that a platform carries on its description validates clean, for each of the 20 keys that have one (a key that is an alias gives the profile of its platform).
	/// </summary>
	/// <param name="deviceType">The device type key.</param>
	[Theory]
	[MemberData(nameof(KeysWithAProfile))]
	public void Registry_ProfileOfEveryKey_ValidatesClean(string deviceType)
	{
		// Arrange
		ResolvedPortStateProfile? resolved = AllDrivers.Registry.GetPortStateProfile(deviceType);
		Assert.NotNull(resolved);
		List<PlatformViolation> violations = [];

		// Act
		resolved.Profile.Validate("Extensions[port-state]", violations);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the 20 device type keys have a profile, and that no other key of the registry has one.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OnEveryRegisteredKey_ExistsExactlyForTheTwentyKeys()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] withProfile = [.. registry.DeviceTypes.Where(key => registry.GetPortStateProfile(key) is not null)];

		// Assert
		Assert.NotEmpty(withProfile);
		Assert.All(withProfile, key => Assert.Contains(key, _keysWithAProfile));
		Assert.All(_keysWithAProfile, key => Assert.Contains(key, withProfile));
		foreach (string key in registry.DeviceTypes)
		{
			Assert.Equal(_keysWithAProfile.Contains(key), registry.GetPortStateProfile(key) is not null);
		}
	}

	/// <summary>
	/// Verifies which keys share one profile (an alias shares the profile of its platform, and VRPv8 shares the one of VRP) and that every other key has a profile of its own: 20 keys, 14 profiles.
	/// </summary>
	[Fact]
	public void Profiles_AreSharedByTheKeysOfOnePlatformAndByNoOther()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		PortStateProfile[] distinct = [.. _keysWithAProfile.Select(key => registry.GetPortStateProfile(key)!.Profile).Distinct(ReferenceEqualityComparer.Instance).OfType<PortStateProfile>()];

		// Assert
		Assert.Equal(14, distinct.Length);
		foreach (string first in _keysWithAProfile)
		{
			foreach (string second in _keysWithAProfile)
			{
				Assert.Equal(PlatformOf(first) == PlatformOf(second), ReferenceEquals(registry.GetPortStateProfile(first)!.Profile, registry.GetPortStateProfile(second)!.Profile));
			}
		}
	}

	/// <summary>
	/// Verifies that the letter case gives the profile of the key, and that a protocol suffix gives none: the suffixed name is not registered.
	/// </summary>
	/// <param name="deviceType">The device type key.</param>
	[Theory]
	[MemberData(nameof(KeysWithAProfile))]
	public void GetPortStateProfile_WithOtherCase_IsTheProfileOfTheKey_AndWithASuffixNone(string deviceType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		DeviceDriverRegistry registry = AllDrivers.Registry;
		ResolvedPortStateProfile? bare = registry.GetPortStateProfile(deviceType);

		// Assert
		Assert.NotNull(bare);
		Assert.Null(registry.GetPortStateProfile(deviceType + "_ssh"));
		Assert.Null(registry.GetPortStateProfile(deviceType + "_telnet"));
		Assert.Same(bare.Profile, registry.GetPortStateProfile(deviceType.ToUpperInvariant())!.Profile);
	}

	/// <summary>
	/// Verifies that the wireless controller reaches the descriptor of Cisco IOS, that only the profile is excluded, and that the profile of Cisco IOS lists exactly that exclusion.
	/// </summary>
	[Fact]
	public void CiscoIosProfile_ExcludesOnlyTheWirelessController()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool found = registry.TryGetPlatform("cisco_ioswlc", out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.Equal("cisco_ios", platform!.Name);
		Assert.True(platform.Extensions.ContainsKey(PortStateProfile.KEY));
		PortStateProfile profile = registry.GetPortStateProfile("cisco_ios")!.Profile;
		Assert.Equal(["cisco_ioswlc"], profile.ExceptDeviceTypes);
		Assert.Same(profile, registry.GetPortStateProfile("cisco_xe")!.Profile);
		Assert.Null(registry.GetPortStateProfile("cisco_ioswlc"));
	}

	/// <summary>
	/// Verifies that no profile of a vendor package other than the one of Cisco IOS excludes a device type: the alias keys of VyOS keep the profile of the platform.
	/// </summary>
	[Fact]
	public void Profiles_ExceptTheOneOfCiscoIos_ExcludeNothing()
	{
		// Act
		PortStateProfile?[] carried = [.. _keysThatCarryTheirProfile.Where(static key => key != "cisco_ios").Select(static key => AllDrivers.Registry.GetPortStateProfile(key)?.Profile)];

		// Assert
		Assert.All(carried, static profile => Assert.NotNull(profile));
		Assert.All(carried, static profile => Assert.Empty(profile!.ExceptDeviceTypes));
	}

	/// <summary>
	/// Verifies the facts about each platform that the Port/Down flow relies on: whether a change needs a commit (derived from the commit model of the platform), whether the candidate is shared (derived
	/// from its lifetime), whether remediation needs an explicit allow pattern, whether remediation is trusted, and whether the status output leads with the interface name.
	/// </summary>
	/// <param name="deviceType">The device type key.</param>
	/// <param name="commitAfter">Whether a change takes effect with a commit.</param>
	/// <param name="sharedCandidate">Whether the candidate is shared between sessions.</param>
	/// <param name="requiresExplicitAllow">Whether remediation needs an allow pattern.</param>
	/// <param name="supportsRemediation">Whether remediation is trusted.</param>
	/// <param name="readsItsName">Whether the status output leads with the interface name.</param>
	[Theory]
	[InlineData("cisco_ios", false, false, false, true, true)]
	[InlineData("cisco_xe", false, false, false, true, true)]
	[InlineData("cisco_nxos", false, false, false, true, true)]
	[InlineData("cisco_xr", true, false, false, true, true)]
	[InlineData("cisco_asa", false, false, false, true, true)]
	[InlineData("arista_eos", false, false, false, true, true)]
	[InlineData("juniper", true, true, false, true, true)]
	[InlineData("juniper_junos", true, true, false, true, true)]
	[InlineData("paloalto_panos", true, true, false, false, false)]
	[InlineData("fortinet", false, false, false, false, false)]
	[InlineData("huawei", false, false, false, true, true)]
	[InlineData("huawei_vrp", false, false, false, true, true)]
	[InlineData("huawei_vrpv8", true, false, false, true, true)]
	[InlineData("vyos", true, false, false, true, false)]
	[InlineData("vyatta_vyos", true, false, false, true, false)]
	[InlineData("brocade_vyos", true, false, false, true, false)]
	[InlineData("linux", false, false, true, true, false)]
	[InlineData("frr", false, false, false, true, true)]
	[InlineData("nokia_srl", true, false, false, true, true)]
	public void Profile_OfAPlatform_HasTheFlagsTheFlowReliesOn(string deviceType, bool commitAfter, bool sharedCandidate, bool requiresExplicitAllow, bool supportsRemediation, bool readsItsName)
	{
		// Act
		ResolvedPortStateProfile resolved = AllDrivers.Registry.GetPortStateProfile(deviceType)!;

		// Assert
		Assert.Equal(commitAfter, resolved.CommitAfter);
		Assert.Equal(sharedCandidate, resolved.SharedCandidate);
		Assert.Equal(requiresExplicitAllow, resolved.Profile.RequiresExplicitAllow);
		Assert.Equal(supportsRemediation, resolved.Profile.SupportsRemediation);
		Assert.Equal(readsItsName, resolved.Profile.NamePattern is not null);
		Assert.Equal(supportsRemediation, resolved.Profile.ShutdownCommands.Count > 0 && resolved.Profile.NoShutdownCommands.Count > 0);
	}

	/// <summary>
	/// Verifies the facts about MikroTik RouterOS that the Port/Down flow relies on: a command takes effect when it is entered (no commit, no candidate), the interface is disabled and enabled by name, and remediation
	/// is trusted. The commands are those of the captures: the status read lists the one interface (<c>/interface print terse without-paging where name=&lt;name&gt;</c>, which prints one line for an interface the device
	/// has and nothing for one it does not have), and the change is <c>/interface disable</c> and <c>/interface enable</c>.
	/// </summary>
	[Fact]
	public void Profile_OfMikroTik_HasTheFlagsAndTheChangeCommandsTheFlowReliesOn()
	{
		// Arrange
		ResolvedPortStateProfile? resolved = AllDrivers.Registry.GetPortStateProfile("mikrotik_routeros");
		Assert.NotNull(resolved);

		// Act
		PortStateProfile profile = resolved.Profile;

		// Assert
		Assert.False(resolved.CommitAfter);
		Assert.False(resolved.SharedCandidate);
		Assert.False(profile.RequiresExplicitAllow);
		Assert.True(profile.SupportsRemediation);
		Assert.Equal(["/interface disable {interface}"], profile.ShutdownCommands);
		Assert.Equal(["/interface enable {interface}"], profile.NoShutdownCommands);
		Assert.Equal("/interface print terse without-paging where name={interface}", profile.StatusCommand);
		Assert.Equal(profile.StatusCommand, profile.DiagnosticCommands[0]);
		Assert.Contains(PortStateProfile.INTERFACE_PLACEHOLDER, profile.StatusCommand, StringComparison.Ordinal);
		Assert.Empty(profile.ErrDisabledPatterns);
		Assert.Empty(profile.ExceptDeviceTypes);
	}

	/// <summary>
	/// Verifies that the management interface of a platform is protected on that platform only: FRRouting and Nokia SR Linux name theirs, no other profile does.
	/// </summary>
	[Fact]
	public void Profiles_NameAManagementInterfaceOnFrrAndNokiaSrlOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] withManagement = [.. _keysWithAProfile.Where(key => registry.GetPortStateProfile(key)!.Profile.ManagementInterfacePatterns.Count > 0)];

		// Assert
		Assert.Equal(["frr", "nokia_srl"], withManagement);
		Assert.Equal([@"^eth0(?:\.\d+)?$"], registry.GetPortStateProfile("frr")!.Profile.ManagementInterfacePatterns);
		Assert.Equal([@"^(?:mgmt|system)0(?:\.\d+)?$"], registry.GetPortStateProfile("nokia_srl")!.Profile.ManagementInterfacePatterns);
	}

	/// <summary>
	/// Verifies that every diagnostic command of every profile is single-line, read-only (it starts with a read-only verb and has none of the forms that change a device, write a file or chain a command), scoped to the
	/// interface and led by the status command, and that every pattern is a pattern the linear-time engine accepts. These are checks of the platforms, not rules of the profile.
	/// </summary>
	/// <param name="deviceType">The device type key.</param>
	[Theory]
	[MemberData(nameof(KeysWithAProfile))]
	public void Profile_OfAPlatform_HasReadOnlyInterfaceScopedDiagnostics(string deviceType)
	{
		// Arrange
		const string NAME = "Eth1/1";
		PortStateProfile profile = AllDrivers.Registry.GetPortStateProfile(deviceType)!.Profile;

		// Act
		string[] commands = [.. profile.DiagnosticCommands.Select(template => PortStateProfile.Render(template, NAME))];

		// Assert
		Assert.NotEmpty(commands);
		Assert.Equal(PortStateProfile.Render(profile.StatusCommand, NAME), commands[0]);
		Assert.All(commands, command =>
		{
			Assert.DoesNotContain('\n', command);
			Assert.DoesNotContain('\r', command);
			Assert.Contains(NAME, command, StringComparison.Ordinal);
			Assert.True(IsReadOnlyDiagnostic(command), $"A diagnostic command of '{deviceType}' is not read-only: {command}");
		});
		List<string> patterns = [.. profile.AdminDownPatterns, .. profile.OperUpPatterns, .. profile.OperDownPatterns, .. profile.ErrDisabledPatterns, .. profile.NotFoundPatterns, .. profile.ManagementInterfacePatterns];
		if (profile.NamePattern is not null)
		{
			patterns.Add(profile.NamePattern);
		}

		Assert.All(patterns, pattern => Assert.Null(Record.Exception(() => new Regex(pattern, PortStateProfile.PATTERN_OPTIONS, Regex.InfiniteMatchTimeout))));
	}

	/// <summary>
	/// Verifies the guard of the read-only diagnostics itself, so that the check above is not vacuous: a command that starts with a read-only verb but changes the device, writes a file or runs a second command
	/// is refused. Every command here starts with a verb of the allow-list and holds the interface name, so only the forbidden shapes can make the guard fail.
	/// </summary>
	/// <param name="command">The command, with the interface name in it.</param>
	[Theory]
	[InlineData("ip link set dev Eth1/1 down")]
	[InlineData("ip link set Eth1/1 up")]
	[InlineData("ip addr add 10.0.0.1/24 dev Eth1/1")]
	[InlineData("ip addr del 10.0.0.1/24 dev Eth1/1")]
	[InlineData("ip link delete Eth1/1")]
	[InlineData("ip neigh flush dev Eth1/1")]
	[InlineData("ethtool -s Eth1/1 speed 100 duplex full")]
	[InlineData("ethtool -E Eth1/1 magic 0x1 value 0")]
	[InlineData("ethtool -f Eth1/1 firmware.bin")]
	[InlineData("ethtool -K Eth1/1 rx off")]
	[InlineData("ethtool -t Eth1/1")]
	[InlineData("ethtool -p Eth1/1")]
	[InlineData("ethtool --change Eth1/1 speed 100")]
	[InlineData("ethtool --flash Eth1/1 firmware.bin")]
	[InlineData("diagnose netlink interface clear Eth1/1")]
	[InlineData("diagnose sys kill 11 Eth1/1")]
	[InlineData("diagnose hardware deviceinfo nic reset Eth1/1")]
	[InlineData("get system interface physical Eth1/1 ; reboot")]
	[InlineData("show interfaces Eth1/1 ; reload")]
	[InlineData("show interfaces Eth1/1 > flash:out.txt")]
	[InlineData("show interfaces Eth1/1 | redirect flash:out.txt")]
	[InlineData("show log messages | save /var/tmp/Eth1/1.txt")]
	[InlineData("display interface Eth1/1 | tee flash:out.txt")]
	[InlineData("info from state interface Eth1/1 && set / interface Eth1/1 admin-state disable")]
	public void IsReadOnlyDiagnostic_OfACommandThatChangesTheDeviceOrWritesOrChains_IsFalse(string command)
	{
		// Arrange
		Assert.Contains(_readOnlyVerbs, verb => command.StartsWith(verb, StringComparison.Ordinal));
		Assert.Contains("Eth1/1", command, StringComparison.Ordinal);

		// Act & Assert
		Assert.False(IsReadOnlyDiagnostic(command));
	}

	/// <summary>
	/// Verifies the other side of the guard: the read-only forms of the dual-use verbs and the filters that the built-in profiles use are accepted, so a tighter guard does not turn the suite red for a platform.
	/// </summary>
	/// <param name="command">The command, with the interface name in it.</param>
	[Theory]
	[InlineData("show interfaces Eth1/1")]
	[InlineData("show logging | include Eth1/1")]
	[InlineData("show log messages | match Eth1/1 | last 50")]
	[InlineData("show system lldp neighbor | grep Eth1/1")]
	[InlineData("ip link show Eth1/1")]
	[InlineData("ip -s link show Eth1/1")]
	[InlineData("ethtool Eth1/1")]
	[InlineData("ethtool -S Eth1/1")]
	[InlineData("ethtool -i Eth1/1")]
	[InlineData("diagnose netlink interface list Eth1/1")]
	[InlineData("get system interface physical Eth1/1")]
	[InlineData("info from state interface Eth1/1")]
	public void IsReadOnlyDiagnostic_OfAReadOnlyForm_IsTrue(string command) => Assert.True(IsReadOnlyDiagnostic(command));

	/// <summary>
	/// Verifies that the profile of VRPv8 is the very profile of VRP: the change that VRPv8 needs, a commit, is derived from its commit model and is no field of the profile.
	/// </summary>
	[Fact]
	public void HuaweiVrpv8_ReusesTheProfileOfHuaweiAndDerivesItsCommit()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		ResolvedPortStateProfile huawei = registry.GetPortStateProfile("huawei")!;
		ResolvedPortStateProfile vrpv8 = registry.GetPortStateProfile("huawei_vrpv8")!;

		// Assert
		Assert.Same(huawei.Profile, vrpv8.Profile);
		Assert.False(huawei.CommitAfter);
		Assert.True(vrpv8.CommitAfter);
	}

	// The guard of the read-only diagnostics: the command starts with a verb of the allow-list and has none of the forbidden shapes.
	private static bool IsReadOnlyDiagnostic(string command) =>
		_readOnlyVerbs.Any(verb => command.StartsWith(verb, StringComparison.Ordinal)) && !_forbiddenShapes.Any(shape => shape.IsMatch(command));

	// The first key of the group that shares a profile, or the key itself.
	private static string PlatformOf(string key) => _sharedProfiles.FirstOrDefault(group => group.Contains(key))?[0] ?? key;
}
