// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The harness of a built-in platform for the driver contract suite: its descriptor and registry are read from the registry the harness is given (a test hands it <see cref="AllDrivers.Registry"/>), and what the platform declares, its prompt samples,
/// its scripted devices and their budgets come from data that is independent of the descriptor, so the suite checks the descriptor against something.
/// </summary>
/// <remarks>
/// <para>
/// What the platforms declare is stated here, from other sources than the descriptors: the platforms that have file transfer and those that have no templates are lists below, and no built-in descriptor carries a
/// platform extension but the platform of a vendor package, which carries its port-state profile (<see cref="DriverContractCapabilities.ExtensionKeys"/> lists the key for it and is empty for the others: the profiles of the platforms of the core are held in a table of the profiles project, not in the descriptors); the template platforms that have templates are the entries of the platform file of the template bundle that are not marked
/// <c>no-templates</c>; the keys left out on purpose are those of <see cref="DefaultDriverKeysTests"/>; the scripted devices and the budgets are those of <see cref="SetupLatencyDevices"/> and
/// <see cref="SetupWindowBudgetTests"/>.
/// </para>
/// <para>
/// The prompt samples are written from the prompts the scripted devices of the test kit print, as the engine sees them once the line ends are normalized (a prompt of two lines has a line feed between them), and
/// <c>BuiltInDriverContractTests</c> checks that the engine reads each sample as the suite does.
/// </para>
/// </remarks>
internal sealed class BuiltInDriverHarness : IDriverContractHarness
{
	private static readonly string[] _withFileTransfer = ["cisco_ios", "linux"];

	private static readonly string[] _withoutTemplates = ["frr", "generic", "nokia_srl"];

	// The platforms whose description carries the port-state profile of their own package.
	private static readonly string[] _withPortStateProfile = ["mikrotik_routeros", "nokia_srl", "paloalto_panos", "juniper_junos", "fortinet", "huawei", "huawei_vrpv8", "linux", "frr", "vyos", "arista_eos", "cisco_ios", "cisco_xr", "cisco_nxos", "cisco_asa"];

	private static readonly Lazy<IReadOnlyCollection<string>> _templatePlatforms = new(ReadTemplatePlatforms);

	// What each platform prints at the end of its output, in each mode, and a few texts that must not be taken for a prompt (output, a banner, a prompt followed by what a user typed).
	private static readonly Dictionary<string, DriverPromptSample[]> _promptSamples = new(StringComparer.Ordinal)
	{
		["arista_eos"] = [P("switch>", PlatformMode.User), P("switch#", PlatformMode.Enable), P("switch(config)#", PlatformMode.Config), P("switch(config-if-Et1)#", PlatformMode.Config), N("Arista DCS-7050"), N("switch# show clock")],
		["cisco_asa"] = [P("ciscoasa>", PlatformMode.User), P("ciscoasa#", PlatformMode.Enable), P("ciscoasa(config)#", PlatformMode.Config), N("Cisco Adaptive Security Appliance"), N("ciscoasa# show version")],
		["cisco_ios"] = [P("router>", PlatformMode.User), P("router#", PlatformMode.Enable), P("router(config)#", PlatformMode.Config), P("router(config-if)#", PlatformMode.Config), N("Building configuration..."), N("router# show clock")],
		["cisco_nxos"] = [P("switch>", PlatformMode.User), P("switch#", PlatformMode.Enable), P("switch(config)#", PlatformMode.Config), P("switch(config-if)#", PlatformMode.Config), N("Cisco Nexus Operating System"), N("switch# show clock")],
		["cisco_xr"] = [P("RP/0/RP0/CPU0:xr1#", PlatformMode.User), P("RP/0/RP0/CPU0:xr1(config)#", PlatformMode.Config), P("RP/0/RP0/CPU0:xr1(config-if)#", PlatformMode.Config), N("Building configuration..."), N("RP/0/RP0/CPU0:xr1# show clock")],
		["fortinet"] = [P("fgt # ", PlatformMode.User), P("fgt (global) # ", PlatformMode.User), N("FortiGate-60E"), N("fgt # get system status")],
		["frr"] = [P("n1# ", PlatformMode.User), P("n1(config)# ", PlatformMode.Config), P("n1(config-if)# ", PlatformMode.Config), N("Hello, this is FRRouting"), N("n1# show version")],
		["generic"] = [P("router#", PlatformMode.User), P("router>", PlatformMode.User), P("host$ ", PlatformMode.User), P("host%", PlatformMode.User), N("login: "), N("router# show clock")],
		["huawei"] = [P("<hw>", PlatformMode.User), P("[hw]", PlatformMode.Config), P("[hw-GigabitEthernet0/0/1]", PlatformMode.Config), N("Info: The device is running"), N("<hw>display version")],
		["huawei_vrpv8"] = [P("<hw>", PlatformMode.User), P("[~hw]", PlatformMode.Config), P("[*hw]", PlatformMode.Config), P("[~hw-GigabitEthernet0/0/1]", PlatformMode.Config), N("Info: The device is running")],
		["juniper_junos"] = [P("admin@junos> ", PlatformMode.User), P("[edit]\r\nadmin@junos# ", PlatformMode.Config), N("--- JUNOS 21.4R3-S2.3 Kernel 64-bit"), N("admin@junos> show version")],
		["linux"] = [P("user@host:~$ ", PlatformMode.User), P("root@host:~# ", PlatformMode.Enable), N("Last login: Mon Oct 26 09:12:44 2026"), N("user@host:~$ uname -a")],
		["mikrotik_routeros"] = [P("[admin@CHR] > ", PlatformMode.User), P("[admin@CHR] <SAFE> ", PlatformMode.User), P("[admin@lab1] > ", PlatformMode.User), P("[admin@my router] > ", PlatformMode.User), N("[admin@CHR] > /ip route print detail"), N("interface: "), N("-- [Q quit|D dump|right]"), N("  name: CHR"), N("Taking Safe Mode session... Success!")],
		["nokia_srl"] = [P("--{ running }--[  ]--\nA:admin@n1# ", PlatformMode.User), P("--{ candidate private private-admin }--[  ]--\nA:admin@n1# ", PlatformMode.Candidate), N("Welcome to the Nokia SR Linux CLI."), N("A:admin@n1# info")],
		["paloalto_panos"] = [P("admin@pa> ", PlatformMode.User), P("admin@pa# ", PlatformMode.Config), N("Number of failed attempts since last successful login: 0"), N("admin@pa> show system info")],
		["vyos"] = [P("admin@vy:~$ ", PlatformMode.User), P("[edit]\r\nadmin@vy# ", PlatformMode.Config), N("Welcome to VyOS!"), N("admin@vy:~$ show version")],
	};

	private readonly DeviceDriverRegistry _registry;

	private readonly PlatformDescriptor _descriptor;

	private readonly string? _onlyDeviceType;

	private BuiltInDriverHarness(DeviceDriverRegistry registry, PlatformDescriptor descriptor, string? onlyDeviceType)
	{
		_registry = registry;
		_descriptor = descriptor;
		_onlyDeviceType = onlyDeviceType;
		Capabilities = new DriverContractCapabilities
		{
			IsGeneric = descriptor.Name == "generic",
			ExtensionKeys = _withPortStateProfile.Contains(descriptor.Name) ? ["port-state"] : [],
			HasTemplates = !_withoutTemplates.Contains(descriptor.Name),
			HasFileTransfer = _withFileTransfer.Contains(descriptor.Name),
		};
	}

	/// <summary>Gets the name of every platform with a shell of a registry, ordered: the driver contract is about a command line.</summary>
	/// <param name="registry">The registry.</param>
	/// <returns>The names of the platforms with a shell that the keys of <paramref name="registry"/> stand for.</returns>
	internal static IReadOnlyList<string> PlatformNamesOf(DeviceDriverRegistry registry)
	{
		ArgumentNullException.ThrowIfNull(registry);

		return
		[
			.. registry.DeviceTypes
				.Select(key => PlatformOf(registry, key))
				.Where(static platform => platform.AcceptedLogins.Count > 0)
				.Select(static platform => platform.Name)
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
	}

	/// <inheritdoc/>
	public DriverContractCapabilities Capabilities { get; }

	/// <inheritdoc/>
	public PlatformDescriptor Descriptor => _descriptor;

	/// <inheritdoc/>
	public DeviceDriverRegistry Registry => _registry;

	/// <inheritdoc/>
	public IReadOnlyList<DriverPromptSample> PromptSamples => _promptSamples.TryGetValue(_descriptor.Name, out DriverPromptSample[]? samples) ? samples : [];

	/// <inheritdoc/>
	public IReadOnlyCollection<string>? TemplatePlatforms => _templatePlatforms.Value;

	/// <inheritdoc/>
	public IReadOnlyList<DriverSetupSample> SetupSamples =>
	[
		.. SetupLatencyDevices.All
			.Where(device => _onlyDeviceType is null || device.Id == _onlyDeviceType)
			.Where(device => Registry.TryGetPlatform(device.DeviceType, out PlatformDescriptor? owner) && owner.Name == _descriptor.Name)
			.Select(static device => new DriverSetupSample
			{
				DeviceType = device.DeviceType,
				Protocol = device.Telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike(),
				OpenDevice = device.Attach,
				Command = device.Command,
				HasConfigMode = device.HasConfigMode,
				Password = TestSessions.PASSWORD,
				PrivilegedModeSecret = TestSessions.SECRET,
				Budget = BudgetOf(device.Id),
			}),
	];

	/// <summary>Creates the harness of a built-in platform, with a scripted device for each device type of the platform that has one.</summary>
	/// <param name="registry">The registry that holds the platform.</param>
	/// <param name="platformName">The name of the platform, for example <c>cisco_ios</c>.</param>
	/// <returns>The harness.</returns>
	internal static BuiltInDriverHarness For(DeviceDriverRegistry registry, string platformName)
	{
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentException.ThrowIfNullOrWhiteSpace(platformName);

		return new BuiltInDriverHarness(registry, PlatformOf(registry, platformName), onlyDeviceType: null);
	}

	/// <summary>Creates the harness of the platform of a scripted device of the catalogue, with that scripted device only.</summary>
	/// <param name="registry">The registry that holds the platform.</param>
	/// <param name="id">The name of the scripted device in the catalogue (<see cref="LatencyDevice.Id"/>), for example <c>cisco_ios over telnet</c>.</param>
	/// <returns>The harness.</returns>
	internal static BuiltInDriverHarness ForDeviceType(DeviceDriverRegistry registry, string id)
	{
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		LatencyDevice device = SetupLatencyDevices.All.Single(candidate => candidate.Id == id);
		return new BuiltInDriverHarness(registry, PlatformOf(registry, device.DeviceType), id);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private static PlatformDescriptor PlatformOf(DeviceDriverRegistry registry, string deviceType) =>
		registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform) ? platform : throw new ArgumentException($"The registry holds no platform under '{deviceType}'.", nameof(deviceType));

	private static DriverPromptSample P(string text, PlatformMode mode) => new() { Text = text, Mode = mode };

	private static DriverPromptSample N(string text) => new() { Text = text, IsPrompt = false };

	private static DriverSetupBudget BudgetOf(string deviceType)
	{
		(int open, int enter, int leave, int close) = SetupWindowBudgetTests.Budgets[deviceType];
		return new DriverSetupBudget
		{
			Open = TimeSpan.FromMilliseconds(open),
			EnterConfigMode = TimeSpan.FromMilliseconds(enter),
			LeaveConfigMode = TimeSpan.FromMilliseconds(leave),
			Close = TimeSpan.FromMilliseconds(close),
		};
	}

	// The template platforms that have templates: the entries, not marked no-templates, of the platform file beside the shared bundle and of the platform file inside the template folder of each vendor project.
	private static HashSet<string> ReadTemplatePlatforms()
	{
		string product = Path.GetFullPath(Path.Combine(ContractSources.ProductDirectory, ".."));
		string[] files =
		[
			Path.Combine(product, "Templates", "TextExtract", "bundle-platforms.txt"),
			.. Directory.EnumerateDirectories(Path.Combine(product, "Drivers"))
				.Select(static vendor => Path.Combine(vendor, "templates", "bundle-platforms.txt"))
				.Where(File.Exists)
				.Order(StringComparer.Ordinal),
		];
		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		foreach (string raw in files.SelectMany(File.ReadLines))
		{
			int comment = raw.IndexOf('#', StringComparison.Ordinal);
			string[] words = (comment >= 0 ? raw[..comment] : raw).Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			if (words.Length == 1)
			{
				_ = names.Add(words[0]);
			}
		}

		return names;
	}
}
