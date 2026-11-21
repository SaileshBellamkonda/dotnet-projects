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
public sealed class UmbrellaTemplatesHostTests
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

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the MikroTik package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers a MikroTik command, in either order of registration.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), UseEngineWithAPack);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the MikroTik package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order: the mark is what makes the umbrella
	/// differ from the verb of the vendor.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddMikroTikTemplates()), UseEngineWithAPack);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'mikrotik_routeros'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside the own content of another engine (it lists the platform and holds no pack) is information, that the host starts, and that the engine that was registered later answers.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the other engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndTheOwnContentOfAnotherEngine_AreInformationAndTheLaterEngineAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), UseEngineOwnContent);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal(textExtractFirst ? "engine" : "textextract:name=lab-router", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Verifies that the umbrella on the engine verb of a keyed builder starts without a finding about templates, and that the one parser of the container reads a MikroTik command: the real engine belongs to the whole container, so its scope has no service key and its pack serves every credential domain. A container selects one template engine, so the umbrella on two real TextExtract engines cannot occur; two engines of one container are the real engine and an engine of a third party, which the rows above cover.
	/// </summary>
	[Fact]
	public void TheUmbrellaOnTheEngineVerbOfAKeyedBuilder_ServesTheWholeContainer()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.DoesNotContain(Findings(provider), static finding => finding.Seam is "template-engine" or "template-pack");
		Assert.DoesNotContain(Findings(provider), static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal("textextract:name=lab-router", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Verifies that the umbrella added twice in one callback is no clash with itself: one engine is registered, nothing is written, and the templates are served.
	/// </summary>
	[Fact]
	public void TheUmbrellaAddedTwiceInOneCallback_IsNoClashWithItself_AndTheTemplatesAreServed()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddDefaultTemplates().AddDefaultTemplates());

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		_ = Assert.Single(provider.GetServices<TemplateEngineRegistration>());
		Assert.Empty(Findings(provider));
		Assert.Equal("textextract:name=lab-router", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Verifies that a second call of the verb of the engine with the umbrella replaces the first call and writes no claim for the platform: the only finding is the information of the engine that its selection was replaced, and the templates are served.
	/// </summary>
	[Fact]
	public void TheUmbrellaOnASecondCallOfTheEngineVerb_ReplacesTheFirstCall_AndWritesNoClaim()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates())
			.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		_ = Assert.Single(provider.GetServices<TemplateEngineRegistration>());
		Assert.DoesNotContain(Findings(provider), static finding => finding.Key == MIKROTIK);
		Assert.DoesNotContain(Findings(provider), static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal("textextract:name=lab-router", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Names the first known limit so that a later ruling can flip it: a mark stays after the pack is removed, so a host that removes the group pack and then asks for the pack of the MikroTik package by name on the same engine has that pack counted
	/// with the group, and the host starts with information beside an engine that holds a pack for the platform, where a pack that was asked for by name on both would be a problem. The direction is the safe one.
	/// </summary>
	[Fact]
	public void ARemovedUmbrellaPackAddedAgainByName_IsStillCountedWithTheGroup_AKnownLimit()
	{
		// Arrange
		ServiceCollection services = Chain(
			textExtractFirst: true,
			static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates().RemoveDefaultTemplates().AddMikroTikTemplates()),
			UseEngineWithAPack);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Names the second known limit so that a later ruling can flip it: the mark does not know which pack it was made for, so a different pack that the host adds under the id of the pack of the MikroTik package (the engine replaces a pack by its id) is
	/// counted with the group, and the host starts with information beside an engine that holds a pack for the platform. The direction is the safe one.
	/// </summary>
	[Fact]
	public void ADifferentPackUnderTheIdOfTheUmbrellaPack_IsCountedWithTheGroup_AKnownLimit()
	{
		// Arrange
		ServiceCollection services = Chain(
			textExtractFirst: true,
			static builder => builder.UseTextExtractTemplates(static templates => templates
				.AddDefaultTemplates()
				.AddPack("Contoso.Templates", Pack(MikroTikTemplateExtensions.PACK_ID, Source(Catalog((MIKROTIK, IDENTITY_COMMAND, "other_identity")), new Dictionary<string, string> { ["other_identity"] = Identified("other") }), MIKROTIK))),
			UseEngineWithAPack);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb of the MikroTik package adds the pack: a host that adds it parses the output of a MikroTik command with the template of the package.
	/// </summary>
	[Fact]
	public void AddMikroTikTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal("textextract:name=lab-router", AnswerOf(outcome));
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveMikroTikTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddMikroTikTemplates().RemoveMikroTikTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template replaces it for the platform of the package: the record that the host gets has the field of the new template and not the field of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateMikroTikTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddMikroTikTemplates().UpdateMikroTikTemplate(IDENTITY_TEMPLATE, UPDATED_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal("textextract:host=lab-router", AnswerOf(outcome));
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still read by its own template.
	/// </summary>
	[Fact]
	public void RemoveMikroTikTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddMikroTikTemplates().RemoveMikroTikTemplate(IDENTITY_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Identity(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(MIKROTIK, "/ip arp print terse without-paging", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the umbrella verb that removes the default templates removes the packs that the umbrella added: nothing is served for the platform of any package afterwards, and nothing is written.
	/// </summary>
	[Fact]
	public void RemoveDefaultTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddDefaultTemplates().RemoveDefaultTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);
		ParseOutcome paloAlto = SystemInfo(provider);
		ParseOutcome juniper = Version(provider);
		ParseOutcome fortinet = Status(provider);
		ParseOutcome huawei = Vrp(provider);
		ParseOutcome linux = Pve(provider);
		ParseOutcome arista = Eos(provider);
		ParseOutcome cisco = Ios(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, paloAlto.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, paloAlto.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, juniper.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, juniper.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, fortinet.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, fortinet.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, huawei.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, huawei.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, linux.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, linux.Error);
		foreach (string platform in (string[])[VYOS, VYATTA_VYOS, BROCADE_VYOS])
		{
			ParseOutcome vyos = Arp(provider, platform);
			Assert.Equal(ParseStatus.TemplateNotFound, vyos.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, vyos.Error);
		}

		Assert.Equal(ParseStatus.TemplateNotFound, arista.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, arista.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, cisco.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, cisco.Error);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies the sequence of a host: the default templates added twice are one pack for each package that is served, and removing them once removes all the packs.
	/// </summary>
	/// <param name="remove">Whether the sequence ends with the removal.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddDefaultTemplatesTwice_ThenOptionallyRemove_ServesThePackOrNothing(bool remove)
	{
		// Arrange
		ServiceCollection services = Host(templates =>
		{
			_ = templates.AddDefaultTemplates().AddDefaultTemplates();
			if (remove)
			{
				_ = templates.RemoveDefaultTemplates();
			}
		});

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);
		ParseOutcome paloAlto = SystemInfo(provider);
		ParseOutcome juniper = Version(provider);
		ParseOutcome fortinet = Status(provider);
		ParseOutcome huawei = Vrp(provider);
		ParseOutcome linux = Pve(provider);
		ParseOutcome arista = Eos(provider);
		ParseOutcome cisco = Ios(provider);

		// Assert
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, outcome.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, paloAlto.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, juniper.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, fortinet.Status);
		Assert.Equal(ParseStatus.TemplateNotFound, huawei.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, linux.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, Arp(provider, VYOS).Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, Arp(provider, VYATTA_VYOS).Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, Arp(provider, BROCADE_VYOS).Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, arista.Status);
		Assert.Equal(remove ? ParseStatus.TemplateNotFound : ParseStatus.Parsed, cisco.Status);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a MikroTik command, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForMikroTik()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies that the pack of the MikroTik package is served only while a driver for its platform is registered: with the driver of the package removed from the drivers, the same host gets no template for the MikroTik command, and with the
	/// driver it does.
	/// </summary>
	/// <param name="withDriver">Whether the driver of the MikroTik package is registered.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ThePackIsServedOnlyWhileTheMikroTikDriverIsRegistered(bool withDriver)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (!withDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemoveMikroTikDriver());
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal(withDriver ? ParseStatus.Parsed : ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the PaloAlto package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers a PAN-OS command, in either order of registration: the pack of the PaloAlto package is a pack of the group as the pack of the MikroTik package is.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForPaloAlto_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, PALOALTO));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", PALOALTO, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(SystemInfo(provider), "hostname"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the PaloAlto package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForPaloAlto_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddPaloAltoTemplates()), static builder => UseEngineWithAPack(builder, PALOALTO));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'paloalto_panos'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", PALOALTO, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the umbrella serves the packs of every vendor package that is not experimental, and none for a VRP command: a host that adds the default templates parses the output of a MikroTik command with the template of the MikroTik package, the output of a PAN-OS command with the
	/// template of the PaloAlto package, the output of a Junos command with the template of the Juniper package, the output of a FortiOS command with the template of the Fortinet package, the output of a VRP command with the template of the Huawei package, the output of a Proxmox command with the template of the Linux package, the output of an ARP command, under each of the three names of the platform, with the template of the Vyos package, the output of an EOS command with the template of the Arista package and the output of an IOS version listing with the template of the Cisco package, and the host has no finding.
	/// </summary>
	[Fact]
	public void AddDefaultTemplates_OnTheRealEngine_ServesTheTemplatesOfEveryDefaultVendorPackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddDefaultTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome mikroTik = Identity(provider);
		ParseOutcome paloAlto = SystemInfo(provider);
		ParseOutcome juniper = Version(provider);
		ParseOutcome fortinet = Status(provider);
		ParseOutcome huawei = Vrp(provider);
		ParseOutcome linux = Pve(provider);
		ParseOutcome arista = Eos(provider);
		ParseOutcome cisco = Ios(provider);

		// Assert
		Assert.Equal("textextract:name=lab-router", AnswerOf(mikroTik));
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(paloAlto, "hostname"));
		Assert.Equal("textextract:lab-rtr", FieldAnswerOf(juniper, "hostname"));
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(fortinet, "hostname"));
		Assert.Equal(ParseStatus.TemplateNotFound, huawei.Status);
		Assert.Equal("textextract:7.4-3", FieldAnswerOf(linux, "proxmox_version"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(provider, VYOS), "ip_address"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(provider, VYATTA_VYOS), "ip_address"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(provider, BROCADE_VYOS), "ip_address"));
		Assert.Equal("textextract:lab-sw", FieldAnswerOf(arista, "hostname"));
		Assert.Equal("textextract:15.2(4)E7", FieldAnswerOf(cisco, "version"));
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the PaloAlto package serves the templates of that package and no other: a host that adds it parses the output of a PAN-OS command and gets no template for a MikroTik command, and
	/// the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddPaloAltoTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyPaloAlto = Host(static templates => templates.AddPaloAltoTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider paloAltoProvider = onlyPaloAlto.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(SystemInfo(paloAltoProvider), "hostname"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(paloAltoProvider).Status);
		Assert.Empty(Findings(paloAltoProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the PaloAlto package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemovePaloAltoTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddPaloAltoTemplates().RemovePaloAltoTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = SystemInfo(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the PaloAlto package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdatePaloAltoTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddPaloAltoTemplates().UpdatePaloAltoTemplate(SYSTEM_INFO_TEMPLATE, UPDATED_PALOALTO_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = SystemInfo(provider);

		// Assert
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(outcome, "firewall"));
		Assert.DoesNotContain("hostname", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the PaloAlto package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemovePaloAltoTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddPaloAltoTemplates().RemovePaloAltoTemplate(SYSTEM_INFO_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = SystemInfo(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(PALOALTO, "show jobs all", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a PAN-OS command, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForPaloAlto()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = SystemInfo(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies that the pack of the PaloAlto package is served only while a driver for its platform is registered: with the driver of the package removed from the drivers, the same host gets no template for the PAN-OS command, and with the driver it
	/// does.
	/// </summary>
	/// <param name="withDriver">Whether the driver of the PaloAlto package is registered.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ThePackIsServedOnlyWhileThePaloAltoDriverIsRegistered(bool withDriver)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (!withDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemovePaloAltoDriver());
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddPaloAltoTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = SystemInfo(provider);

		// Assert
		Assert.Equal(withDriver ? ParseStatus.Parsed : ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the Juniper package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers a Junos command, in either order of registration: the pack of the Juniper package is a pack of the group as the packs of the other vendor packages are.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForJuniper_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, JUNIPER));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", JUNIPER, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(Version(provider), "hostname"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Juniper package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForJuniper_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddJuniperTemplates()), static builder => UseEngineWithAPack(builder, JUNIPER));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'juniper_junos'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", JUNIPER, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Juniper package serves the templates of that package and no other: a host that adds it parses the output of a Junos command and gets no template for a MikroTik or a PAN-OS
	/// command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddJuniperTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyJuniper = Host(static templates => templates.AddJuniperTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider juniperProvider = onlyJuniper.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:lab-rtr", FieldAnswerOf(Version(juniperProvider), "hostname"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(juniperProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(juniperProvider).Status);
		Assert.Empty(Findings(juniperProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Version(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Juniper package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveJuniperTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddJuniperTemplates().RemoveJuniperTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Version(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Juniper package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateJuniperTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddJuniperTemplates().UpdateJuniperTemplate(VERSION_TEMPLATE, UPDATED_JUNIPER_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Version(provider);

		// Assert
		Assert.Equal("textextract:lab-rtr", FieldAnswerOf(outcome, "router"));
		Assert.DoesNotContain("hostname", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Juniper package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemoveJuniperTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddJuniperTemplates().RemoveJuniperTemplate(VERSION_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Version(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(JUNIPER, "show lldp neighbors", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a Junos command, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForJuniper()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Version(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies that the pack of the Juniper package is served only while a driver for its platform is registered: with the driver of the package removed from the drivers, the same host gets no template for the Junos command, and with the driver it does.
	/// </summary>
	/// <param name="withDriver">Whether the driver of the Juniper package is registered.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ThePackIsServedOnlyWhileTheJuniperDriverIsRegistered(bool withDriver)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (!withDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemoveJuniperDriver());
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddJuniperTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Version(provider);

		// Assert
		Assert.Equal(withDriver ? ParseStatus.Parsed : ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the Fortinet package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers a FortiOS command, in either order of registration: the pack of the Fortinet package is a pack of the group as the packs of the other vendor packages are.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForFortinet_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, FORTINET));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", FORTINET, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(Status(provider), "hostname"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Fortinet package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForFortinet_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddFortinetTemplates()), static builder => UseEngineWithAPack(builder, FORTINET));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'fortinet'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", FORTINET, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Fortinet package serves the templates of that package and no other: a host that adds it parses the output of a FortiOS command and gets no template for a MikroTik, a PAN-OS
	/// or a Junos command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddFortinetTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyFortinet = Host(static templates => templates.AddFortinetTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider fortinetProvider = onlyFortinet.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(Status(fortinetProvider), "hostname"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(fortinetProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(fortinetProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Version(fortinetProvider).Status);
		Assert.Empty(Findings(fortinetProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Status(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Fortinet package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveFortinetTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddFortinetTemplates().RemoveFortinetTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Status(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Fortinet package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateFortinetTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddFortinetTemplates().UpdateFortinetTemplate(STATUS_TEMPLATE, UPDATED_FORTINET_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Status(provider);

		// Assert
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(outcome, "firewall"));
		Assert.DoesNotContain("hostname", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Fortinet package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemoveFortinetTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddFortinetTemplates().RemoveFortinetTemplate(STATUS_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Status(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(FORTINET, "get system arp", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a FortiOS command, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForFortinet()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Status(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies that the pack of the Fortinet package is served only while a driver for its platform is registered: with the driver of the package removed from the drivers, the same host gets no template for the FortiOS command, and with the driver it does.
	/// </summary>
	/// <param name="withDriver">Whether the driver of the Fortinet package is registered.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ThePackIsServedOnlyWhileTheFortinetDriverIsRegistered(bool withDriver)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (!withDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemoveFortinetDriver());
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddFortinetTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Status(provider);

		// Assert
		Assert.Equal(withDriver ? ParseStatus.Parsed : ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the Huawei package has nothing to report, since the umbrella adds no pack of that experimental package, that the host starts, and that the engine that holds the pack
	/// answers a VRP command, in either order of registration.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForHuawei_HaveNoFindingAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, HUAWEI));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Empty(Findings(provider));
		Assert.Equal("engine", FieldAnswerOf(Vrp(provider), "vrp_version"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Huawei package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForHuawei_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddHuaweiTemplates()), static builder => UseEngineWithAPack(builder, HUAWEI));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'huawei_vrp'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", HUAWEI, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Huawei package serves the templates of that package and no other: a host that adds it parses the output of a VRP command and gets no template for a MikroTik, a PAN-OS,
	/// a Junos or a FortiOS command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddHuaweiTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyHuawei = Host(static templates => templates.AddHuaweiTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider huaweiProvider = onlyHuawei.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:8.180", FieldAnswerOf(Vrp(huaweiProvider), "vrp_version"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(huaweiProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(huaweiProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Version(huaweiProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Status(huaweiProvider).Status);
		Assert.Empty(Findings(huaweiProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Vrp(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Huawei package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveHuaweiTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddHuaweiTemplates().RemoveHuaweiTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Vrp(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Huawei package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateHuaweiTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddHuaweiTemplates().UpdateHuaweiTemplate(VRP_TEMPLATE, UPDATED_HUAWEI_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Vrp(provider);

		// Assert
		Assert.Equal("textextract:8.180", FieldAnswerOf(outcome, "release"));
		Assert.DoesNotContain("vrp_version", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Huawei package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemoveHuaweiTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddHuaweiTemplates().RemoveHuaweiTemplate(VRP_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Vrp(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(HUAWEI, "display vlan", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a VRP command, by the plain name of the platform and for every device type of the Huawei drivers, because the
	/// bundle of the engine does not hold the templates of the platform (and the platform of VRPv8, which falls back to it, has none of its own).
	/// </summary>
	/// <param name="deviceType">The device type of a Huawei driver.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForHuawei(string deviceType)
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome byPlatform = Vrp(provider);
		ParseOutcome byDeviceType = VrpForDeviceType(provider, deviceType);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, byPlatform.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, byPlatform.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, byDeviceType.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, byDeviceType.Error);
	}

	/// <summary>
	/// Verifies, with the real pack, the filter that the engine applies when it reads, for the plain name of the platform: the templates of the platform <c>huawei_vrp</c> are served only while a registered driver lists that platform. The driver of VRP lists it
	/// as its own platform; the driver of VRPv8 lists it as its fallback only until the driver of VRP is removed, because the drivers scope drops a fallback that names the platform of a driver it removes. So with both drivers the pack is served, with the driver of
	/// VRPv8 removed it is still served through the driver of VRP, with the driver of VRP removed nothing lists the platform and it is not served, and with both removed (the verb of the package that removes the two) it is not served either. The bundle of the engine,
	/// which is asked too, holds no template for the platform.
	/// </summary>
	/// <param name="removal">The removal verb of the Huawei package that is applied to the drivers, or <c>none</c>.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData("none", true)]
	[InlineData("RemoveHuaweiVrpv8Driver", true)]
	[InlineData("RemoveHuaweiDriver", false)]
	[InlineData("RemoveHuaweiDrivers", false)]
	public void ThePackIsServedOnlyWhileADriverThatListsItsPlatformIsRegistered_ForHuawei(string removal, bool served)
	{
		// Arrange
		using ServiceProvider provider = HostWithHuaweiPackAfter(removal);

		// Act
		ParseOutcome outcome = Vrp(provider);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:8.180", FieldAnswerOf(outcome, "vrp_version"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies, with the real pack, who reads the pack of the Huawei package, for each device type of the Huawei drivers as a session asks for it: the device types <c>huawei</c> and <c>huawei_vrp</c> of the driver of VRP ask <c>huawei_vrp</c>, and the device
	/// type <c>huawei_vrpv8</c> of the driver of VRPv8 asks <c>huawei_vrpv8</c> and then falls back to <c>huawei_vrp</c>. With both drivers every device type is served. With the driver of VRPv8 removed the device types of the driver of VRP are still served and
	/// <c>huawei_vrpv8</c> is asked alone, under its own name, and is not. With the driver of VRP removed nothing is served for any device type, because the drivers scope drops the fallback of the driver of VRPv8 that names the platform of the driver it removes
	/// (the removal of a driver takes out what hangs on it), so the driver of VRPv8 that stays lists no platform of the pack. With both removed nothing is served.
	/// </summary>
	/// <param name="removal">The removal verb of the Huawei package that is applied to the drivers, or <c>none</c>.</param>
	/// <param name="deviceType">The device type the output is parsed for.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData("none", "huawei", true)]
	[InlineData("none", "huawei_vrp", true)]
	[InlineData("none", "huawei_vrpv8", true)]
	[InlineData("RemoveHuaweiVrpv8Driver", "huawei", true)]
	[InlineData("RemoveHuaweiVrpv8Driver", "huawei_vrp", true)]
	[InlineData("RemoveHuaweiVrpv8Driver", "huawei_vrpv8", false)]
	[InlineData("RemoveHuaweiDriver", "huawei", false)]
	[InlineData("RemoveHuaweiDriver", "huawei_vrp", false)]
	[InlineData("RemoveHuaweiDriver", "huawei_vrpv8", false)]
	[InlineData("RemoveHuaweiDrivers", "huawei", false)]
	[InlineData("RemoveHuaweiDrivers", "huawei_vrp", false)]
	[InlineData("RemoveHuaweiDrivers", "huawei_vrpv8", false)]
	public void TheDeviceTypesOfTheHuaweiDrivers_ReachThePackOnlyThroughARegisteredDriverThatListsItsPlatform(string removal, string deviceType, bool served)
	{
		// Arrange
		using ServiceProvider provider = HostWithHuaweiPackAfter(removal);

		// Act
		ParseOutcome outcome = VrpForDeviceType(provider, deviceType);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:8.180", FieldAnswerOf(outcome, "vrp_version"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies what the removal verbs of the Huawei package leave in the driver registry of a host, so that the rows of the filter above stand on a known state: the verb for one driver removes that driver (the driver of VRP with its alias) and keeps the
	/// other, and the verb for both removes both.
	/// </summary>
	/// <param name="removal">The removal verb that is applied, or <c>none</c>.</param>
	/// <param name="vrpRegistered">Whether the driver of VRP is left, under <c>huawei</c> and <c>huawei_vrp</c>.</param>
	/// <param name="vrpv8Registered">Whether the driver of VRPv8 is left, under <c>huawei_vrpv8</c>.</param>
	[Theory]
	[InlineData("none", true, true)]
	[InlineData("RemoveHuaweiVrpv8Driver", true, false)]
	[InlineData("RemoveHuaweiDriver", false, true)]
	[InlineData("RemoveHuaweiDrivers", false, false)]
	public void TheHuaweiRemovalVerbs_LeaveTheDriversThatTheirNamesSay(string removal, bool vrpRegistered, bool vrpv8Registered)
	{
		// Arrange
		ServiceCollection services = [];
		ApplyHuaweiRemoval(services.AddNetTillerWithDefaultDrivers(), removal);

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Equal(vrpRegistered, registry.IsSupported("huawei"));
		Assert.Equal(vrpRegistered, registry.IsSupported("huawei_vrp"));
		Assert.Equal(vrpv8Registered, registry.IsSupported("huawei_vrpv8"));
	}

	/// <summary>
	/// Verifies the list of template platforms of the driver of VRPv8, which the filter above stands on: the platform of its own and then the platform of VRP as its fallback; and that the fallback goes with the driver of VRP, because the drivers scope drops a
	/// fallback that names the platform of a driver it removes, so the driver of VRPv8 that stays then lists its own platform only.
	/// </summary>
	/// <param name="removal">The removal verb that is applied, or <c>none</c>.</param>
	/// <param name="expected">The template platforms of the driver of VRPv8, in order, joined with commas.</param>
	[Theory]
	[InlineData("none", "huawei_vrpv8,huawei_vrp")]
	[InlineData("RemoveHuaweiDriver", "huawei_vrpv8")]
	public void TheFallbackOfTheVrpv8Driver_GoesWithTheDriverOfVrp(string removal, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		ServiceCollection services = [];
		ApplyHuaweiRemoval(services.AddNetTillerWithDefaultDrivers(), removal);

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] platforms = [.. provider.GetRequiredService<DeviceDriverRegistry>().Resolve("huawei_vrpv8").GetTemplatePlatforms("huawei_vrpv8")];

		// Assert
		Assert.Equal(expected.Split(','), platforms);
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the Linux package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers a Proxmox command, in either order of registration: the pack of the Linux package is a pack of the group as the packs of the other vendor packages are.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForLinux_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, LINUX));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", LINUX, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(Pve(provider), "proxmox_version"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Linux package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForLinux_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddLinuxTemplates()), static builder => UseEngineWithAPack(builder, LINUX));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'linux'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", LINUX, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Linux package serves the templates of that package and no other: a host that adds it parses the output of a Proxmox command and gets no template for a MikroTik, a PAN-OS,
	/// a Junos, a FortiOS or a VRP command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddLinuxTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyLinux = Host(static templates => templates.AddLinuxTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider linuxProvider = onlyLinux.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:7.4-3", FieldAnswerOf(Pve(linuxProvider), "proxmox_version"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(linuxProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(linuxProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Version(linuxProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Status(linuxProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Vrp(linuxProvider).Status);
		Assert.Empty(Findings(linuxProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Pve(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Linux package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveLinuxTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddLinuxTemplates().RemoveLinuxTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Linux package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateLinuxTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddLinuxTemplates().UpdateLinuxTemplate(LINUX_TEMPLATE, UPDATED_LINUX_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		Assert.Equal("textextract:7.4-3", FieldAnswerOf(outcome, "release"));
		Assert.DoesNotContain("proxmox_version", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Linux package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemoveLinuxTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddLinuxTemplates().RemoveLinuxTemplate(LINUX_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Pve(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(LINUX, "vzlist", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a Proxmox command, because the bundle of the engine does not hold the templates of the platform of
	/// the Linux package.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForLinux()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, with the real pack, the filter that the engine applies when it reads: the templates of the platform <c>linux</c> are served only while a registered driver lists that platform, so that with the driver of the Linux package registered the
	/// pack answers, and with that driver removed, by the verb of the package or by the group of the driver, nothing lists the platform and it is not served. The bundle of the engine, which is asked too, holds no template for the platform.
	/// </summary>
	/// <param name="removal">The removal that is applied to the drivers, <c>RemoveLinuxDriver</c> for the verb of the package, <c>RemoveGroup</c> for the group <c>Linux</c>, or <c>none</c>.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData("none", true)]
	[InlineData("RemoveLinuxDriver", false)]
	[InlineData("RemoveGroup", false)]
	public void ThePackIsServedOnlyWhileTheLinuxDriverIsRegistered(string removal, bool served)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		switch (removal)
		{
			case "RemoveLinuxDriver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveLinuxDriver());
				break;
			case "RemoveGroup":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveGroup("Linux"));
				break;
			default:
				Assert.Equal("none", removal);
				break;
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddLinuxTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:7.4-3", FieldAnswerOf(outcome, "proxmox_version"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies that the pack of the Linux package is not served to a host that registers no Linux driver at all: the host has the built-in drivers and no default drivers, and adds the pack, and the templates are not served, because no driver lists the platform.
	/// </summary>
	[Fact]
	public void ThePackIsNotServedToAHostThatNeverRegisteredTheLinuxDriver()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller().UseTextExtractTemplates(static templates => templates.AddLinuxTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for one of the three names of the Vyos package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers an ARP command for that name, in either order of registration: the pack of the Vyos package is a pack of the group as the packs of the other vendor packages are, whatever the name.
	/// </summary>
	/// <param name="platform">The name of the platform that the engine of the third party holds a pack for.</param>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(VYOS, true)]
	[InlineData(VYOS, false)]
	[InlineData(VYATTA_VYOS, true)]
	[InlineData(VYATTA_VYOS, false)]
	[InlineData(BROCADE_VYOS, true)]
	[InlineData(BROCADE_VYOS, false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForVyos_AreInformationAndTheEngineThatHoldsThePackAnswers(string platform, bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), builder => UseEngineWithAPack(builder, platform));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", platform, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(Arp(provider, platform), "ip_address"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Vyos package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order, for each of the three names.
	/// </summary>
	/// <param name="platform">The name of the platform that the engine of the third party holds a pack for.</param>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(VYOS, true)]
	[InlineData(VYOS, false)]
	[InlineData(VYATTA_VYOS, true)]
	[InlineData(VYATTA_VYOS, false)]
	[InlineData(BROCADE_VYOS, true)]
	[InlineData(BROCADE_VYOS, false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForVyos_AreAProblemThatFailsTheStart(string platform, bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddVyosTemplates()), builder => UseEngineWithAPack(builder, platform));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key '" + platform + "'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", platform, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, with the REAL verb of the Vyos package, the rule that a pack under an engine is a problem only when the engine reads no format of the pack and has no content of its own for the platform: the pack of the package, which is written in the format of TextExtract and serves three names, is added under an engine of a third party that reads only its own
	/// format (one problem for each of the three names, which fails the start), and is no problem under TextExtract, under an engine that reads both formats, or under an engine that lists the three names itself.
	/// </summary>
	/// <param name="engine">The engine that the verb is called under: <c>textextract</c>, or the formats that the engine of the third party reads.</param>
	/// <param name="listsPlatforms">Whether the engine of the third party lists the three names.</param>
	/// <param name="problem">Whether the pack is a problem under the engine.</param>
	[Theory]
	[InlineData("textextract", false, false)]
	[InlineData("acme-format", false, true)]
	[InlineData("acme-format", true, false)]
	[InlineData("acme-format,textextract", false, false)]
	public void TheRealVyosVerbUnderAnEngine_IsAProblemOnlyWhenTheEngineReadsNoFormatOfItAndHasNoContentOfItsOwn(string engine, bool listsPlatforms, bool problem)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(engine);
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = engine == "textextract"
			? builder.UseTextExtractTemplates(static templates => templates.AddVyosTemplates())
			: builder.UseSelectingEngineTemplates(ACME_FORMAT, engine.Split(','), listsPlatforms ? [VYOS, VYATTA_VYOS, BROCADE_VYOS] : [], static templates => templates.AddVyosTemplates());

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		string[] keys = [.. Findings(provider).Where(static finding => finding.Seam == "template-pack").Select(static finding => finding.Key).Order(StringComparer.Ordinal)];
		if (problem)
		{
			Assert.Equal(["vyos-templates.acme-format.brocade_vyos", "vyos-templates.acme-format.vyatta_vyos", "vyos-templates.acme-format.vyos"], keys);
			Assert.All(Findings(provider).Where(static finding => finding.Seam == "template-pack"), static finding => Assert.Equal(new FeatureFinding("template-pack", finding.Key, null, FeatureSeverity.Problem, UNREADABLE_TEXT, CORE_OWNER), finding));
			Assert.Equal(3, failure?.Failures.Count());
		}
		else
		{
			Assert.Empty(keys);
			Assert.Null(failure);
		}
	}

	/// <summary>
	/// Verifies, with the owner's chain and the real verb, that <c>UseTextExtractTemplates</c> and an engine of a third party that reads only its own format and is given the pack of the Vyos package are a start-up problem in either order, and that the problem names the engine, the pack and the platform, once for each of the three names, so a host learns that nothing is served for any of them.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheOwnersChain_WithTheRealVyosVerbOnAnEngineThatCannotReadTheFormat_IsAStartUpProblem(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static _ => { }), static builder => builder.UseSelectingEngineTemplates(ACME_FORMAT, [ACME_FORMAT], [], static templates => templates.AddVyosTemplates()));

		// Act
		OptionsValidationException? failure = StartFailure(services);

		// Assert
		string[] expected =
		[
			"NetTiller feature problem on the seam 'template-pack' (key 'vyos-templates.acme-format.brocade_vyos'): " + UNREADABLE_TEXT,
			"NetTiller feature problem on the seam 'template-pack' (key 'vyos-templates.acme-format.vyatta_vyos'): " + UNREADABLE_TEXT,
			"NetTiller feature problem on the seam 'template-pack' (key 'vyos-templates.acme-format.vyos'): " + UNREADABLE_TEXT,
		];
		Assert.NotNull(failure);
		string[] actual = [.. failure.Failures.Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Vyos package serves the templates of that package and no other, under each of its three names: a host that adds it parses the output of an ARP command under all three, and gets no template for a MikroTik, a PAN-OS, a Junos, a FortiOS, a VRP or a Proxmox command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddVyosTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyVyos = Host(static templates => templates.AddVyosTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider vyosProvider = onlyVyos.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(vyosProvider, VYOS), "ip_address"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(vyosProvider, VYATTA_VYOS), "ip_address"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(vyosProvider, BROCADE_VYOS), "ip_address"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Version(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Status(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Vrp(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Pve(vyosProvider).Status);
		Assert.Empty(Findings(vyosProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Arp(mikroTikProvider, VYOS).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Arp(mikroTikProvider, VYATTA_VYOS).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Arp(mikroTikProvider, BROCADE_VYOS).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Vyos package removes it for all three names: nothing is served for any of them afterwards.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void RemoveVyosTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform(string platform)
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddVyosTemplates().RemoveVyosTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Vyos package replaces it by the name of the template, so that all three names of the platform are served by the new template: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void UpdateVyosTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackageForEveryName(string platform)
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddVyosTemplates().UpdateVyosTemplate(VYOS_TEMPLATE, UPDATED_VYOS_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(outcome, "address"));
		Assert.DoesNotContain("ip_address", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Vyos package removes that template and no other, for all three names: the command of the removed template has no template, and the command of another template of the pack is still read by its own template.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void RemoveVyosTemplate_OnTheRealEngine_RemovesThatTemplateOnly(string platform)
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddVyosTemplates().RemoveVyosTemplate(VYOS_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Arp(provider, platform);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(platform, "show ip bgp summary", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for an ARP command under any of the three names of the platform of the Vyos package, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForVyos(string platform)
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, with the real pack, the filter that the engine applies when it reads: the templates of the three names of the Vyos package are served only while a registered driver lists them, so that with the driver of the Vyos package registered the pack answers under all three names, and with that driver removed, by the verb of the package or by the group of the driver, nothing lists any of the names and none is served (the removal of the one driver takes the aliases with it). The bundle of the engine, which is asked too, holds no template for the platform.
	/// </summary>
	/// <param name="removal">The removal that is applied to the drivers, <c>RemoveVyosDriver</c> for the verb of the package, <c>RemoveGroup</c> for the group <c>Vyos</c>, or <c>none</c>.</param>
	/// <param name="platform">The name of the platform that is parsed.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData("none", VYOS, true)]
	[InlineData("none", VYATTA_VYOS, true)]
	[InlineData("none", BROCADE_VYOS, true)]
	[InlineData("RemoveVyosDriver", VYOS, false)]
	[InlineData("RemoveVyosDriver", VYATTA_VYOS, false)]
	[InlineData("RemoveVyosDriver", BROCADE_VYOS, false)]
	[InlineData("RemoveGroup", VYOS, false)]
	[InlineData("RemoveGroup", VYATTA_VYOS, false)]
	[InlineData("RemoveGroup", BROCADE_VYOS, false)]
	public void ThePackIsServedOnlyWhileTheVyosDriverIsRegistered(string removal, string platform, bool served)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		switch (removal)
		{
			case "RemoveVyosDriver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveVyosDriver());
				break;
			case "RemoveGroup":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveGroup("Vyos"));
				break;
			default:
				Assert.Equal("none", removal);
				break;
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddVyosTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(outcome, "ip_address"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies that the pack of the Vyos package is not served to a host that registers no Vyos driver at all: the host has the built-in drivers and no default drivers, and adds the pack, and the templates are not served under any of the three names, because no driver lists them.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void ThePackIsNotServedToAHostThatNeverRegisteredTheVyosDriver(string platform)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller().UseTextExtractTemplates(static templates => templates.AddVyosTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the Arista package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers an EOS command, in either order of registration: the pack of the Arista package is a pack of the group as the packs of the other vendor packages are.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForArista_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, ARISTA));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", ARISTA, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(Eos(provider), "hostname"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Arista package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForArista_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddAristaTemplates()), static builder => UseEngineWithAPack(builder, ARISTA));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'arista_eos'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", ARISTA, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Arista package serves the templates of that package and no other: a host that adds it parses the output of an EOS command and gets no template for a MikroTik, a PAN-OS,
	/// a Junos, a FortiOS or a VRP command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddAristaTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyArista = Host(static templates => templates.AddAristaTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider aristaProvider = onlyArista.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:lab-sw", FieldAnswerOf(Eos(aristaProvider), "hostname"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(aristaProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(aristaProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Version(aristaProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Status(aristaProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Vrp(aristaProvider).Status);
		Assert.Empty(Findings(aristaProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Eos(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Arista package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveAristaTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddAristaTemplates().RemoveAristaTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Eos(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Arista package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateAristaTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddAristaTemplates().UpdateAristaTemplate(EOS_TEMPLATE, UPDATED_ARISTA_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Eos(provider);

		// Assert
		Assert.Equal("textextract:lab-sw", FieldAnswerOf(outcome, "switch"));
		Assert.DoesNotContain("hostname", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Arista package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemoveAristaTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddAristaTemplates().RemoveAristaTemplate(EOS_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Eos(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(ARISTA, "show vlan", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for an EOS command, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForArista()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Eos(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, with the real pack, the filter that the engine applies when it reads: the templates of the platform <c>arista_eos</c> are served only while a registered driver lists that platform. The driver of Arista lists it as its own platform, so with
	/// the driver the pack is served, and with the driver removed (the verb of the package) nothing lists the platform and the pack is not served. The bundle of the engine, which is asked too, holds no template for the platform.
	/// </summary>
	/// <param name="removeDriver">Whether the removal verb of the Arista package is applied to the drivers.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public void ThePackIsServedOnlyWhileADriverThatListsItsPlatformIsRegistered_ForArista(bool removeDriver, bool served)
	{
		// Arrange
		using ServiceProvider provider = HostWithAristaPackAfter(removeDriver);

		// Act
		ParseOutcome outcome = Eos(provider);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:lab-sw", FieldAnswerOf(outcome, "hostname"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies what the removal verb of the Arista package leaves in the driver registry of a host, so that the rows of the filter above stand on a known state: the driver of Arista is registered under its key until the verb is applied, and then it is not.
	/// </summary>
	/// <param name="removeDriver">Whether the removal verb is applied.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TheAristaRemovalVerb_LeavesTheDriverThatItsNameSays(bool removeDriver)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (removeDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemoveAristaDriver());
		}

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Equal(!removeDriver, registry.IsSupported(ARISTA));
	}

	/// <summary>
	/// Verifies the list of template platforms of the driver of Arista, which the filter above stands on: the platform of its own and no other, so the pack is reached for the device type <c>arista_eos</c> only.
	/// </summary>
	[Fact]
	public void TheTemplatePlatformsOfTheAristaDriver_AreItsOwnPlatformOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers();

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] platforms = [.. provider.GetRequiredService<DeviceDriverRegistry>().Resolve(ARISTA).GetTemplatePlatforms(ARISTA)];

		// Assert
		Assert.Equal(["arista_eos"], platforms);
	}
}
