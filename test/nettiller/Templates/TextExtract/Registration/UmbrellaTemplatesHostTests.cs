// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0001 // The tests call the verbs of the experimental Huawei package.

using GoldBull.NetTiller.Templates.TextExtract.Parsing;
using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.SelectingTemplateEngine;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of the default templates of the umbrella package on a real host with the real TextExtract engine: the packs of the MikroTik, PaloAlto, Juniper, Fortinet, Huawei, Linux, Vyos, Arista and Cisco packages that <c>AddDefaultTemplates</c> adds count as content of the engine's own and not as an
/// explicit claim, so the umbrella beside an engine of a third party that holds the pack for the same platform starts with information and the engine that was asked for the pack answers, in either order; the verb of the vendor by name beside such an
/// engine is still a problem; the verbs of the MikroTik package, of the PaloAlto package, of the Juniper package, of the Fortinet package, of the Huawei package, of the Linux package, of the Vyos package, of the Arista package and of the umbrella change what the real engine serves, and the packs of the Huawei package, of the Linux package, of the Vyos package (which serves three names) and of the Arista package are served while a driver that reads them is registered; the real verb of the Vyos package beside an engine that reads no format of the pack is a start-up problem; and the two known limits of the mark are named, so that a later ruling can flip them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class UmbrellaTemplatesHostTests
{
	private const string MIKROTIK = "mikrotik_routeros";

	private const string IDENTITY_COMMAND = "/system identity print";

	private const string IDENTITY_OUTPUT = "  name: lab-router\n";

	private const string IDENTITY_TEMPLATE = "mikrotik_routeros_system_identity_print";

	private const string PALOALTO = "paloalto_panos";

	private const string SYSTEM_INFO_COMMAND = "show system info";

	private const string SYSTEM_INFO_OUTPUT = "hostname: lab-fw\noperational-mode: normal\n";

	private const string SYSTEM_INFO_TEMPLATE = "paloalto_panos_show_system_info";

	private const string JUNIPER = "juniper_junos";

	private const string VERSION_COMMAND = "show version";

	private const string VERSION_OUTPUT = "Hostname: lab-rtr\nModel: mx204\n";

	private const string VERSION_TEMPLATE = "juniper_junos_show_version";

	private const string FORTINET = "fortinet";

	private const string STATUS_COMMAND = "get system status";

	private const string STATUS_OUTPUT = "Hostname: lab-fw\nOperation Mode: NAT\n";

	private const string STATUS_TEMPLATE = "fortinet_get_system_status";

	private const string HUAWEI = "huawei_vrp";

	private const string VRP_COMMAND = "display version";

	private const string VRP_OUTPUT = "Huawei Versatile Routing Platform Software\nVRP (R) software, Version 8.180 (NE40E V800R011C00SPC200)\nCopyright (C) 2012-2018 Huawei Technologies Co., Ltd.\nHUAWEI NE40E-X2-M8A uptime is 161 days, 0 hour, 20 minutes\n\n";

	private const string VRP_TEMPLATE = "huawei_vrp_display_version";

	private const string LINUX = "linux";

	private const string LINUX_COMMAND = "pveversion";

	private const string LINUX_OUTPUT = "pve-manager/7.4-3/9002ab8a (running kernel: 5.15.102-1-pve)\n";

	private const string LINUX_TEMPLATE = "linux_pveversion";

	private const string VYOS = "vyos";

	private const string VYATTA_VYOS = "vyatta_vyos";

	private const string BROCADE_VYOS = "brocade_vyos";

	private const string VYOS_COMMAND = "show arp";

	private const string VYOS_OUTPUT = "Address                  HWtype  HWaddress           Flags Mask            Iface\n10.0.0.1                 ether   00:0c:29:aa:bb:cc   C                     eth0\n";

	private const string VYOS_TEMPLATE = "vyatta_vyos_show_arp";

	private const string ARISTA = "arista_eos";

	private const string EOS_COMMAND = "show hostname";

	private const string EOS_OUTPUT = "Hostname: lab-sw\nFQDN: lab-sw.example.net\n";

	private const string EOS_TEMPLATE = "arista_eos_show_hostname";

	private const string UNREADABLE_TEXT = "The pack has no variant in a format that the engine reads, and the engine has no content of its own for the platform, so nothing is served for the platform. Add a variant in a format the engine reads, or use an engine that reads the format of the pack.";

	private const string ACME_FORMAT = "acme-format";

	private const string LAB = "lab";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string NO_TEMPLATE_TEXT = "No template matches the platform and the command.";

	// The fixed texts of the findings, written out here so that a change of the wording is a deliberate change of this test.
	private const string INFORMATION_TEXT = "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.";

	private const string CLASH_TEXT = "Two registered template engines each hold a template pack for this platform, and only one of them can answer it. Remove the pack from one of the engines, or use one engine for the platform.";

	// A template that reads the same output as the template of the package, with another name for the field.
	private const string UPDATED_TEMPLATE = "textextract 1\n\nfield HOST `\\S+`\n\nstate Start\n  match `\\s*name:\\s+{{HOST}}\\s*$` then emit\n  match `\\s*$`\n  match `.` then abort\n";

	// A template that reads the same output as the template of the PaloAlto package, with another name for the field.
	private const string UPDATED_PALOALTO_TEMPLATE = "textextract 1\n\nfield FIREWALL `\\S+`\n\nstate Start\n  match `hostname:\\s+{{FIREWALL}}` then emit\n  match `.`\n";

	// A template that reads the same output as the template of the Juniper package, with another name for the field.
	private const string UPDATED_JUNIPER_TEMPLATE = "textextract 1\n\nfield ROUTER `\\S+`\n\nstate Start\n  match `Hostname:\\s+{{ROUTER}}` then emit\n  match `.`\n";

	// A template that reads the same output as the template of the Fortinet package, with another name for the field.
	private const string UPDATED_FORTINET_TEMPLATE = "textextract 1\n\nfield FIREWALL `\\S+`\n\nstate Start\n  match `Hostname:\\s+{{FIREWALL}}` then emit\n  match `.`\n";

	// A template that reads the same output as the template of the Linux package, with another name for the field.
	private const string UPDATED_LINUX_TEMPLATE = "textextract 1\n\nfield RELEASE `\\S+`\n\nstate Start\n  match `pve-manager/{{RELEASE}}/\\w+\\s+\\(`\n  match `.`\n";

	// A template that reads the same output as the template of the Vyos package, with another name for the field.
	private const string UPDATED_VYOS_TEMPLATE = "textextract 1\n\nfield ADDRESS `[A-Fa-f0-9:\\.]+`\n\nstate Start\n  match `{{ADDRESS}}\\s+ether\\s.*` then emit\n  match `.`\n";

	// A template that reads the same output as the template of the Huawei package, with another name for the field.
	private const string UPDATED_HUAWEI_TEMPLATE = "textextract 1\n\nfield RELEASE `\\S+`\n\nstate Start\n  match `.*software,\\s+Version\\s+{{RELEASE}}` then emit\n  match `.`\n";

	// A template that reads the same output as the template of the Arista package, with another name for the field.
	private const string UPDATED_ARISTA_TEMPLATE = "textextract 1\n\nfield SWITCH `\\S+`\n\nstate Start\n  match `Hostname:\\s+{{SWITCH}}` then emit\n  match `.`\n";

	// An engine of a third party that holds a pack of its own format for the platform of the MikroTik package: an explicit claim.
	private static INetTillerBuilder UseEngineWithAPack(INetTillerBuilder builder) => UseEngineWithAPack(builder, MIKROTIK);

	// An engine of a third party that holds a pack of its own format for the given platform: an explicit claim.
	private static INetTillerBuilder UseEngineWithAPack(INetTillerBuilder builder, string platform) =>
		builder.UseSelectingEngineTemplates(ACME_FORMAT, [ACME_FORMAT], [platform], templates => templates.AddPack(VENDOR_OWNER, In(ACME_FORMAT, "engine-pack", new EmptyTemplateSource(), [platform])));

	// An engine of a third party that lists the platform of the MikroTik package and holds no pack: content of its own.
	private static INetTillerBuilder UseEngineOwnContent(INetTillerBuilder builder) =>
		builder.UseSelectingEngineTemplates(ACME_FORMAT, [ACME_FORMAT], [MIKROTIK], static _ => { });

	private static ServiceCollection Chain(bool textExtractFirst, Func<INetTillerBuilder, INetTillerBuilder> textExtract, Func<INetTillerBuilder, INetTillerBuilder> engine)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = textExtractFirst ? engine(textExtract(builder)) : textExtract(engine(builder));
		return services;
	}

	private static ServiceCollection Host(Action<ITemplatesBuilder> templates)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(templates);
		return services;
	}

	// What the start of a host does with the problems of the features: the validation of the options of NetTiller, which ValidateOnStart runs and which the first use of the client runs otherwise.
	private static OptionsValidationException? StartFailure(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		try
		{
			_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
			return null;
		}
		catch (OptionsValidationException failure)
		{
			return failure;
		}
	}

	private static FeatureFinding[] Findings(ServiceProvider provider) => [.. provider.GetRequiredService<FeatureCatalog>().Findings];

	private static ParseOutcome Identity(ServiceProvider provider) => provider.GetRequiredService<ICliOutputParser>().TryParse(MIKROTIK, IDENTITY_COMMAND, IDENTITY_OUTPUT);

	private static ParseOutcome SystemInfo(ServiceProvider provider) => provider.GetRequiredService<ICliOutputParser>().TryParse(PALOALTO, SYSTEM_INFO_COMMAND, SYSTEM_INFO_OUTPUT);

	private static ParseOutcome Version(ServiceProvider provider) => provider.GetRequiredService<ICliOutputParser>().TryParse(JUNIPER, VERSION_COMMAND, VERSION_OUTPUT);

	private static ParseOutcome Status(ServiceProvider provider) => provider.GetRequiredService<ICliOutputParser>().TryParse(FORTINET, STATUS_COMMAND, STATUS_OUTPUT);

	// The output of a VRP command parsed for the platform of the templates of VRP, by its plain name.
	private static ParseOutcome Vrp(ServiceProvider provider) => provider.GetRequiredService<ICliOutputParser>().TryParse(HUAWEI, VRP_COMMAND, VRP_OUTPUT);

	// The output of a Proxmox version command parsed for the platform of the templates of Linux hosts, by its plain name.
	private static ParseOutcome Pve(ServiceProvider provider) => provider.GetRequiredService<ICliOutputParser>().TryParse(LINUX, LINUX_COMMAND, LINUX_OUTPUT);

	// The output of an ARP command parsed for one of the three names of the platform of the templates of VyOS.
	private static ParseOutcome Arp(ServiceProvider provider, string platform) => provider.GetRequiredService<ICliOutputParser>().TryParse(platform, VYOS_COMMAND, VYOS_OUTPUT);

	// The output of an EOS command parsed for the platform of the templates of EOS, by its plain name.
	private static ParseOutcome Eos(ServiceProvider provider) => provider.GetRequiredService<ICliOutputParser>().TryParse(ARISTA, EOS_COMMAND, EOS_OUTPUT);

	// The output of an IOS version listing parsed for the platform of the templates of IOS, by its plain name.
	private static ParseOutcome Ios(ServiceProvider provider) => provider.GetRequiredService<ICliOutputParser>().TryParse(CISCO_PLATFORM, CISCO_VERSION_COMMAND, BundleSamples.SHOW_VERSION);

	// The output of a VRP command parsed for a device type of a Huawei driver, as a session asks for it: the platforms that the driver of the device type lists, or the name of the device type alone when no driver is registered for it, and the first platform whose
	// templates read the output answers.
	private static ParseOutcome VrpForDeviceType(ServiceProvider provider, string deviceType)
	{
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		string[] platforms = registry.TryResolve(deviceType, out DeviceDriver? driver) ? [.. driver.GetTemplatePlatforms(deviceType)] : [deviceType];
		ParseOutcome outcome = new(ParseStatus.TemplateNotFound, []);
		foreach (string platform in platforms)
		{
			outcome = parser.TryParse(platform, VRP_COMMAND, VRP_OUTPUT);
			if (outcome.Status != ParseStatus.TemplateNotFound)
			{
				return outcome;
			}
		}

		return outcome;
	}

	// A host with the default drivers, in which the removal verb of the Huawei package that the row names is applied to the drivers, and the TextExtract engine holds the pack of the Huawei package.
	private static ServiceProvider HostWithHuaweiPackAfter(string removal)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		ApplyHuaweiRemoval(builder, removal);
		_ = builder.UseTextExtractTemplates(static templates => templates.AddHuaweiTemplates());
		return services.BuildServiceProvider();
	}

	private static void ApplyHuaweiRemoval(INetTillerBuilder builder, string removal)
	{
		switch (removal)
		{
			case "RemoveHuaweiVrpv8Driver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveHuaweiVrpv8Driver());
				break;
			case "RemoveHuaweiDriver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveHuaweiDriver());
				break;
			case "RemoveHuaweiDrivers":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveHuaweiDrivers());
				break;
			default:
				Assert.Equal("none", removal);
				break;
		}
	}

	// A host with the default drivers, in which the removal verb of the Arista package is applied to the drivers when the row says so, and the TextExtract engine holds the pack of the Arista package.
	private static ServiceProvider HostWithAristaPackAfter(bool removeDriver)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (removeDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemoveAristaDriver());
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddAristaTemplates());
		return services.BuildServiceProvider();
	}

	// Which engine made the record of an outcome for a PAN-OS, Junos, FortiOS, VRP, Proxmox or EOS command: the engine of the third party (its record holds its own field), or TextExtract, whose record holds the fields of the template and gives here the value of the one that is named.
	private static string FieldAnswerOf(ParseOutcome outcome, string field)
	{
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		ParsedRecord record = Assert.Single(outcome.Records);
		return record.Values.ContainsKey(CustomTemplateEngine.ENGINE_FIELD) ? "engine" : "textextract:" + record.Values[field];
	}

	// Which engine made the record of an outcome: the engine of the third party (its record holds its own field), or TextExtract (its record holds the fields of the template).
	private static string AnswerOf(ParseOutcome outcome)
	{
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		ParsedRecord record = Assert.Single(outcome.Records);
		return record.Values.ContainsKey(CustomTemplateEngine.ENGINE_FIELD) ? "engine" : "textextract:" + string.Join(',', record.Values.Select(static pair => pair.Key + "=" + pair.Value));
	}
}
