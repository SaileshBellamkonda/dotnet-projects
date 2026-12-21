// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The driver registry: every device type of the default registry resolves to a driver (which builds and validates the platform description, compiling its regular expressions), every
/// platform with a shell accepts at least one of the session protocols the host registered (by the login style of the protocol), and the registry the container hands out holds the same device types, reached over the same protocols.
/// </summary>
internal static class DriverRegistryStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("drivers");
		DeviceDriverRegistry registry = host.Provider.GetRequiredService<DeviceDriverRegistry>();

		// The session protocols of the host are the descriptors that its credential domains registered, SSH first: a platform is reached over the ones whose login style its description accepts.
		TransportDescriptor[] hostProtocols =
		[
			host.Provider.GetRequiredKeyedService<TransportDescriptor>(SmokeHost.SSH_KEY),
			host.Provider.GetRequiredService<TransportDescriptor>(),
		];

		int resolved = 0;
		int ssh = 0;
		int telnet = 0;
		List<string> failed = [];
		foreach (string deviceType in registry.DeviceTypes)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (registry.TryResolve(deviceType, out DeviceDriver? driver) && driver is not null)
			{
				resolved++;
			}
			else
			{
				failed.Add(deviceType);
			}

			if (!registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform))
			{
				failed.Add(deviceType + " (no platform)");
				continue;
			}

			IReadOnlyList<string> protocols = ProtocolsOf(platform, hostProtocols);
			if (protocols.Contains(SshOptions.PROTOCOL_KEY, StringComparer.Ordinal))
			{
				ssh++;
			}

			if (protocols.Contains(TelnetOptions.PROTOCOL_KEY, StringComparer.Ordinal))
			{
				telnet++;
			}

			// The platform of a device without a shell takes no session protocol.
			if (protocols.Count == 0 && deviceType != "endpoint_only")
			{
				failed.Add(deviceType + " (no protocol)");
			}
		}

		SmokeOutput.Fact("device types", SmokeOutput.Number(registry.DeviceTypes.Count));
		SmokeOutput.Fact("resolved", SmokeOutput.Number(resolved));
		SmokeOutput.Fact("over ssh", SmokeOutput.Number(ssh));
		SmokeOutput.Fact("over telnet", SmokeOutput.Number(telnet));
		SmokeOutput.Check("every default device type resolves to a driver", failed.Count == 0 && resolved == registry.DeviceTypes.Count);
		// The subject of this step is the default registration of a host that adds the default drivers. The container builds its registry from the driver model that AddNetTiller seeds with the generic drivers of the core and that the default drivers of the umbrella fill with the drivers of the vendor packages, so it is not the
		// static default; it holds the device types of the static default and the device types that the ten vendor packages that are not experimental add (MikroTik, Nokia, PaloAlto, Juniper, Fortinet, Linux, Frr, Vyos, Arista and Cisco), the generic ones reached over the same protocols as in the static default, the MikroTik, Nokia, Fortinet, Linux, Frr, Vyos (the platform with its two aliases) and Cisco ASA ones
		// over SSH only and the Juniper (the platform with its alias), Arista, Cisco IOS (the platform with its two aliases), IOS XR, NX-OS and PaloAlto ones over SSH and Telnet. This is the one place that names the default registry: the smoke host has no test kit to read it from.
		string[] sshOnlyVendorDeviceTypes = ["mikrotik_routeros", "nokia_srl", "fortinet", "linux", "frr", "vyos", "vyatta_vyos", "brocade_vyos", "cisco_asa"];
		string[] sshAndTelnetVendorDeviceTypes = ["paloalto_panos", "juniper_junos", "juniper", "arista_eos", "cisco_ios", "cisco_xe", "cisco_ioswlc", "cisco_xr", "cisco_nxos"];
		string[] vendorDeviceTypes = [.. sshOnlyVendorDeviceTypes, .. sshAndTelnetVendorDeviceTypes];
		string[] expectedDeviceTypes = [.. DeviceDriverRegistry.Default.DeviceTypes.Concat(vendorDeviceTypes).Order(StringComparer.Ordinal)];
		SmokeOutput.Check(
			"the container hands out the default registry",
			registry.DeviceTypes.SequenceEqual(expectedDeviceTypes, StringComparer.Ordinal)
				&& registry.DeviceTypes.Where(deviceType => !vendorDeviceTypes.Contains(deviceType)).All(deviceType => ProtocolsOf(registry, deviceType, hostProtocols).SequenceEqual(ProtocolsOf(DeviceDriverRegistry.Default, deviceType, hostProtocols), StringComparer.Ordinal))
				&& sshOnlyVendorDeviceTypes.All(deviceType => ProtocolsOf(registry, deviceType, hostProtocols).SequenceEqual([SshOptions.PROTOCOL_KEY], StringComparer.Ordinal))
				&& sshAndTelnetVendorDeviceTypes.All(deviceType => ProtocolsOf(registry, deviceType, hostProtocols).SequenceEqual([SshOptions.PROTOCOL_KEY, TelnetOptions.PROTOCOL_KEY], StringComparer.Ordinal)));

		SmokeOutput.Check("a device type with a protocol suffix is not supported", !registry.IsSupported("cisco_ios_telnet") && !registry.IsSupported("cisco_ios_ssh"));
		SmokeOutput.Check("a made-up device type is not supported", !registry.IsSupported("smoke_unknown"));

		try
		{
			_ = registry.Resolve("smoke_unknown");
			SmokeOutput.Fail("resolving a made-up device type did not throw");
		}
		catch (DeviceUnsupportedException ex)
		{
			SmokeOutput.Fact("unknown device type", ex.Message);
		}

		SmokeOutput.Fact("linux protocols", string.Join(',', ProtocolsOf(registry, "linux", hostProtocols)));
		SmokeOutput.Fact("cisco_ios protocols", string.Join(',', ProtocolsOf(registry, "cisco_ios", hostProtocols)));

		// The default templates of the umbrella add the packs of the MikroTik, PaloAlto, Juniper, Fortinet, Linux, Vyos and Arista packages and the four packs of the Cisco package, whose templates are embedded in those assemblies and read through the template source, so a native build has to keep the resources of
		// every vendor assembly and not only those of the host. The scope that the verb is called on collects the packs and nothing else, in the order of the verb.
		PackScope scope = new();
		_ = scope.AddDefaultTemplates();
		SmokeOutput.Check("the default templates add the pack of each vendor package that holds templates", scope.Packs.Count == 11);
		await CheckPackAsync(scope.Packs[0], "mikrotik template files", "the pack of the MikroTik templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[1], "paloalto template files", "the pack of the PaloAlto templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[2], "juniper template files", "the pack of the Juniper templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[3], "fortinet template files", "the pack of the Fortinet templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[4], "linux template files", "the pack of the Linux templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[5], "vyos template files", "the pack of the Vyos templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[6], "arista template files", "the pack of the Arista templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[7], "cisco ios template files", "the pack of the Cisco IOS templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[8], "cisco xr template files", "the pack of the Cisco IOS XR templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[9], "cisco nxos template files", "the pack of the Cisco NX-OS templates reads a template and its catalog from the assembly of the package", cancellationToken);
		await CheckPackAsync(scope.Packs[10], "cisco asa template files", "the pack of the Cisco ASA templates reads a template and its catalog from the assembly of the package", cancellationToken);

		await RunExperimentalAsync(cancellationToken);
	}

	// No verb of the umbrella adds the experimental Huawei package, so the host adds it with its own verbs, and the native build has to keep its drivers and its embedded templates as it keeps the others.
	private static async Task RunExperimentalAsync(CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
#pragma warning disable GBNP0001 // The smoke host covers the experimental package, which a host adds by name.
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers());
		PackScope scope = new();
		_ = scope.AddHuaweiTemplates();
#pragma warning restore GBNP0001
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		string[] deviceTypes = ["huawei", "huawei_vrp", "huawei_vrpv8"];

		SmokeOutput.Check(
			"the experimental package adds its device types",
			deviceTypes.All(registry.IsSupported) && registry.DeviceTypes.Count == DeviceDriverRegistry.Default.DeviceTypes.Count + deviceTypes.Length);
		SmokeOutput.Check("the experimental package adds one template pack", scope.Packs.Count == 1);
		await CheckPackAsync(scope.Packs[0], "huawei template files", "the pack of the Huawei templates reads a template and its catalog from the assembly of the package", cancellationToken);
	}

	// Reads the catalog and the first template of a pack through its template source, and prints how many templates the source names.
	private static async Task CheckPackAsync(TemplatePack pack, string factName, string checkName, CancellationToken cancellationToken)
	{
		ITemplateSource templates = pack.Variants.Single().Source;
		string[] templateNames = [.. templates.Names.Where(static name => name.EndsWith(".textextract", StringComparison.Ordinal))];
		using StreamReader catalog = new(templates.Open("index.textextract-catalog"), Encoding.UTF8);
		using StreamReader first = new(templates.Open(templateNames[0]), Encoding.UTF8);
		SmokeOutput.Fact(factName, SmokeOutput.Number(templateNames.Length));
		string? catalogLine = await catalog.ReadLineAsync(cancellationToken);
		string? templateLine = await first.ReadLineAsync(cancellationToken);
		SmokeOutput.Check(checkName, catalogLine?.StartsWith('#') == true && templateLine?.StartsWith('#') == true);
	}

	// The names of the protocols whose login style the platform accepts, in the order of the protocols.
	private static IReadOnlyList<string> ProtocolsOf(PlatformDescriptor platform, TransportDescriptor[] protocols) =>
		[.. protocols.Where(protocol => platform.AcceptedLogins.Contains(protocol.Login)).Select(static protocol => protocol.Key)];

	private static IReadOnlyList<string> ProtocolsOf(DeviceDriverRegistry registry, string deviceType, TransportDescriptor[] protocols) =>
		registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform) ? ProtocolsOf(platform, protocols) : [];

	// A templates scope that holds the packs that are added to it and nothing else.
	private sealed class PackScope : ITemplatesBuilder
	{
		public List<TemplatePack> Packs { get; } = [];

		public IServiceCollection Services { get; } = new ServiceCollection();

		public string? Name => null;

		public IReadOnlyCollection<string> ReadableFormats => ["textextract"];

		public ITemplatesBuilder AddPack(string owner, TemplatePack pack)
		{
			Packs.Add(pack);
			return this;
		}

		public ITemplatesBuilder RemovePack(string owner, string packId) => this;

		public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content) => this;

		public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName) => this;
	}
}
