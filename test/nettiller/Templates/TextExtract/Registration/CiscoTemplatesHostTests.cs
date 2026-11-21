// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Parsing;
using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.SelectingTemplateEngine;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of the packs of the Cisco package on a real host with the real TextExtract engine: each verb of the package serves the templates of its own platform and no other, the removal verbs and the verbs that replace or remove one template
/// change what the engine serves, a host that only selects TextExtract gets no template for a Cisco command, the packs are served only while a driver that lists their platform is registered (and the platforms <c>cisco_xe</c> and <c>cisco_ioswlc</c>
/// reach the IOS templates through that driver), the umbrella beside an engine of a third party that holds a pack for a Cisco platform is information and the verb of the package by name is a problem, and an entry that names several templates
/// gives the set of all of them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoTemplatesHostTests
{
	private const string IOS = "cisco_ios";

	private const string XR = "cisco_xr";

	private const string NXOS = "cisco_nxos";

	private const string ASA = "cisco_asa";

	private const string ACME_FORMAT = "acme-format";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string NO_TEMPLATE_TEXT = "No template matches the platform and the command.";

	// The fixed texts of the findings, written out here so that a change of the wording is a deliberate change of this test.
	private const string INFORMATION_TEXT = "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.";

	private const string CLASH_TEXT = "Two registered template engines each hold a template pack for this platform, and only one of them can answer it. Remove the pack from one of the engines, or use one engine for the platform.";

	// A template that reads the release of an IOS version listing into one field, whatever the platform and the name of the template that it replaces.
	private const string UPDATED_TEMPLATE = "textextract 1\n\nfield RELEASE `[^,\\s]+`\n\nstate Start\n  match `.*Version\\s+{{RELEASE}},` then emit\n  match `.`\n";

	private static readonly string[] _platforms = [ASA, IOS, NXOS, XR];

	// The command of the sample output of a platform: the command whose template of the package reads the fixture.
	private static string CommandOf(string platform) => platform switch
	{
		IOS => "show version",
		XR => "show version",
		NXOS => "show ip pim neighbor vrf all",
		ASA => "show module",
		_ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "The platform has no sample."),
	};

	// The output of the command of CommandOf, from a curated fixture of the test project or from the shared samples.
	private static string OutputOf(string platform) => platform switch
	{
		IOS => BundleSamples.SHOW_VERSION,
		XR => CuratedOutput(XR, "show_version", "cisco_xr_show_version2"),
		NXOS => CuratedOutput(NXOS, "show_ip_pim_neighbor_vrf_all", "cisco_nxos_show_ip_pim_neighbor_vrf_all"),
		ASA => CuratedOutput(ASA, "show_module", "cisco_asa_show_module_03"),
		_ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "The platform has no sample."),
	};

	private static ITemplatesBuilder AddPack(ITemplatesBuilder templates, string platform) => platform switch
	{
		IOS => templates.AddCiscoIosTemplates(),
		XR => templates.AddCiscoXrTemplates(),
		NXOS => templates.AddCiscoNxosTemplates(),
		ASA => templates.AddCiscoAsaTemplates(),
		_ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "The platform has no pack."),
	};

	private static ITemplatesBuilder RemovePack(ITemplatesBuilder templates, string platform) => platform switch
	{
		IOS => templates.RemoveCiscoIosTemplates(),
		XR => templates.RemoveCiscoXrTemplates(),
		NXOS => templates.RemoveCiscoNxosTemplates(),
		ASA => templates.RemoveCiscoAsaTemplates(),
		_ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "The platform has no pack."),
	};

	private static ITemplatesBuilder UpdateTemplate(ITemplatesBuilder templates, string platform, string name, string content) => platform switch
	{
		IOS => templates.UpdateCiscoIosTemplate(name, content),
		XR => templates.UpdateCiscoXrTemplate(name, content),
		NXOS => templates.UpdateCiscoNxosTemplate(name, content),
		ASA => templates.UpdateCiscoAsaTemplate(name, content),
		_ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "The platform has no pack."),
	};

	private static ITemplatesBuilder RemoveTemplate(ITemplatesBuilder templates, string platform, string name) => platform switch
	{
		IOS => templates.RemoveCiscoIosTemplate(name),
		XR => templates.RemoveCiscoXrTemplate(name),
		NXOS => templates.RemoveCiscoNxosTemplate(name),
		ASA => templates.RemoveCiscoAsaTemplate(name),
		_ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "The platform has no pack."),
	};

	private static ServiceCollection Host(Action<ITemplatesBuilder> templates)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(templates);
		return services;
	}

	// A host with the default drivers, in which the removal verb of the Cisco package that the row names is applied to the drivers, and the TextExtract engine holds the four packs of the Cisco package.
	private static ServiceProvider HostWithTheCiscoPacksAfter(string removal)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		switch (removal)
		{
			case "RemoveCiscoIosDriver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveCiscoIosDriver());
				break;
			case "RemoveCiscoXrDriver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveCiscoXrDriver());
				break;
			case "RemoveCiscoNxosDriver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveCiscoNxosDriver());
				break;
			case "RemoveCiscoAsaDriver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveCiscoAsaDriver());
				break;
			case "RemoveCiscoDrivers":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveCiscoDrivers());
				break;
			default:
				Assert.Equal("none", removal);
				break;
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddCiscoTemplates());
		return services.BuildServiceProvider();
	}

	// An engine of a third party that holds a pack of its own format for the given platform: an explicit claim.
	private static INetTillerBuilder UseEngineWithAPack(INetTillerBuilder builder, string platform) =>
		builder.UseSelectingEngineTemplates(ACME_FORMAT, [ACME_FORMAT], [platform], templates => templates.AddPack(VENDOR_OWNER, In(ACME_FORMAT, "engine-pack", new EmptyTemplateSource(), [platform])));

	private static ServiceCollection Chain(bool textExtractFirst, Func<INetTillerBuilder, INetTillerBuilder> textExtract, Func<INetTillerBuilder, INetTillerBuilder> engine)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = textExtractFirst ? engine(textExtract(builder)) : textExtract(engine(builder));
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

	// The sample command of a platform parsed for the platform, by its plain name.
	private static ParseOutcome Parse(ServiceProvider provider, string platform) => provider.GetRequiredService<ICliOutputParser>().TryParse(platform, CommandOf(platform), OutputOf(platform));

	// The platforms of the Cisco package, in ordinal order, for which the sample command is served by some template.
	private static string[] ServedPlatforms(ServiceProvider provider) => [.. _platforms.Where(platform => Parse(provider, platform).Status != ParseStatus.TemplateNotFound)];

	// The IOS version listing parsed for a device type of a Cisco driver, as a session asks for it: the platforms that the driver of the device type lists, or the name of the device type alone when no driver is registered for it, and the first platform
	// whose templates read the listing answers.
	private static ParseOutcome VersionForDeviceType(ServiceProvider provider, string deviceType)
	{
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		string[] platforms = registry.TryResolve(deviceType, out DeviceDriver? driver) ? [.. driver.GetTemplatePlatforms(deviceType)] : [deviceType];
		ParseOutcome outcome = new(ParseStatus.TemplateNotFound, []);
		foreach (string platform in platforms)
		{
			outcome = parser.TryParse(platform, "show version", BundleSamples.SHOW_VERSION);
			if (outcome.Status != ParseStatus.TemplateNotFound)
			{
				return outcome;
			}
		}

		return outcome;
	}

	// Which engine made the record of an outcome: the engine of the third party (its record holds its own field), or TextExtract (its record holds the fields of the template).
	private static string AnswerOf(ParseOutcome outcome)
	{
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		return outcome.Records[0].Values.ContainsKey(CustomTemplateEngine.ENGINE_FIELD) ? "engine" : "textextract";
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the four packs of the Cisco package serves the templates of each platform: the record that the host gets for the sample command of the platform has the value that the template of the package reads
	/// from the sample.
	/// </summary>
	/// <param name="platform">The template platform.</param>
	/// <param name="field">The field of the first record.</param>
	/// <param name="value">The value that the template reads into the field.</param>
	[Theory]
	[InlineData("cisco_ios", "version", "15.2(4)E7")]
	[InlineData("cisco_xr", "version", "6.5.1")]
	[InlineData("cisco_nxos", "neighbor", "192.0.2.2")]
	[InlineData("cisco_asa", "model", "ASA5585-SSP-40")]
	public void AddCiscoTemplates_OnTheRealEngine_ServesTheTemplatesOfEachPlatform(string platform, string field, string value)
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddCiscoTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Parse(provider, platform);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(value, outcome.Records[0].Values[field]);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb of one platform serves the templates of that platform and no other: a host that adds it gets a template for the sample command of its platform and none for the other three.
	/// </summary>
	/// <param name="served">The platform that the verb serves.</param>
	[Theory]
	[InlineData("cisco_asa")]
	[InlineData("cisco_ios")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_xr")]
	public void AddCiscoPlatformTemplates_OnTheRealEngine_ServesThatPlatformOnly(string served)
	{
		// Arrange
		ServiceCollection services = Host(templates => AddPack(templates, served));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] platforms = ServedPlatforms(provider);

		// Assert
		Assert.Equal([served], platforms);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the four packs removes them: nothing is served for the four platforms afterwards, and the lookup gives the text of a missing template.
	/// </summary>
	[Fact]
	public void RemoveCiscoTemplates_AfterTheAdd_LeavesNoTemplateForTheFourPlatforms()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddCiscoTemplates().RemoveCiscoTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Parse(provider, IOS);

		// Assert
		Assert.Empty(ServedPlatforms(provider));
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of one platform removes that pack and no other: the other three platforms are still served.
	/// </summary>
	/// <param name="removed">The platform whose pack is removed.</param>
	/// <param name="expectedServed">The platforms that are still served, in ordinal order, joined with a comma.</param>
	[Theory]
	[InlineData("cisco_asa", "cisco_ios,cisco_nxos,cisco_xr")]
	[InlineData("cisco_ios", "cisco_asa,cisco_nxos,cisco_xr")]
	[InlineData("cisco_nxos", "cisco_asa,cisco_ios,cisco_xr")]
	[InlineData("cisco_xr", "cisco_asa,cisco_ios,cisco_nxos")]
	public void RemoveCiscoPlatformTemplates_AfterTheAddOfAllFour_RemovesThatPackOnly(string removed, string expectedServed)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expectedServed);
		ServiceCollection services = Host(templates => RemovePack(templates.AddCiscoTemplates(), removed));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] platforms = ServedPlatforms(provider);

		// Assert
		Assert.Equal(expectedServed.Split(','), platforms);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of a pack replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	/// <param name="platform">The template platform of the pack.</param>
	/// <param name="template">The name of the template of the pack that is replaced.</param>
	[Theory]
	[InlineData("cisco_asa", "cisco_asa_show_version")]
	[InlineData("cisco_ios", "cisco_ios_show_version")]
	[InlineData("cisco_nxos", "cisco_nxos_show_version")]
	[InlineData("cisco_xr", "cisco_xr_show_version")]
	public void UpdateCiscoPlatformTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePack(string platform, string template)
	{
		// Arrange
		ServiceCollection services = Host(templates => UpdateTemplate(AddPack(templates, platform), platform, template, UPDATED_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = provider.GetRequiredService<ICliOutputParser>().TryParse(platform, "show version", BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		ParsedRecord record = Assert.Single(outcome.Records);
		Assert.Equal(["release"], record.Values.Keys);
		Assert.Equal("15.2(4)E7", record.Values["release"]);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of a pack removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still read by its
	/// own template.
	/// </summary>
	/// <param name="platform">The template platform of the pack.</param>
	/// <param name="template">The name of the template of the pack that is removed.</param>
	/// <param name="command">The command of the removed template.</param>
	/// <param name="otherCommand">A command of another template of the pack.</param>
	[Theory]
	[InlineData("cisco_asa", "cisco_asa_show_version", "show version", "show module")]
	[InlineData("cisco_ios", "cisco_ios_show_version", "show version", "show ip interface")]
	[InlineData("cisco_nxos", "cisco_nxos_show_version", "show version", "show ip pim neighbor vrf all")]
	[InlineData("cisco_xr", "cisco_xr_show_version", "show version", "show bgp neighbors")]
	public void RemoveCiscoPlatformTemplate_OnTheRealEngine_RemovesThatTemplateOnly(string platform, string template, string command, string otherCommand)
	{
		// Arrange
		ServiceCollection services = Host(templates => RemoveTemplate(AddPack(templates, platform), platform, template));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		ParseOutcome removed = parser.TryParse(platform, command, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome other = parser.TryParse(platform, otherCommand, "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a Cisco command, by the plain name of each platform and for every device type of the Cisco drivers,
	/// because the bundle of the engine does not hold the templates of the four platforms (and the platforms of the device types <c>cisco_xe</c> and <c>cisco_ioswlc</c>, which fall back to IOS, have none of their own).
	/// </summary>
	/// <param name="deviceType">The device type of a Cisco driver.</param>
	[Theory]
	[InlineData("cisco_asa")]
	[InlineData("cisco_ios")]
	[InlineData("cisco_ioswlc")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_xe")]
	[InlineData("cisco_xr")]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForCisco(string deviceType)
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome byDeviceType = VersionForDeviceType(provider, deviceType);

		// Assert
		Assert.Empty(ServedPlatforms(provider));
		Assert.Equal(ParseStatus.TemplateNotFound, byDeviceType.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, byDeviceType.Error);
	}

	/// <summary>
	/// Verifies, with the real pack, the filter that the engine applies when it reads, for the plain name of each platform: the templates of a platform are served only while a driver that lists the platform is registered, so the removal of the driver of a
	/// platform stops the pack of that platform and no other.
	/// </summary>
	/// <param name="removal">The removal verb of the Cisco package that is applied to the drivers, or <c>none</c>.</param>
	/// <param name="expectedServed">The platforms that are still served, in ordinal order, joined with a comma.</param>
	[Theory]
	[InlineData("none", "cisco_asa,cisco_ios,cisco_nxos,cisco_xr")]
	[InlineData("RemoveCiscoIosDriver", "cisco_asa,cisco_nxos,cisco_xr")]
	[InlineData("RemoveCiscoXrDriver", "cisco_asa,cisco_ios,cisco_nxos")]
	[InlineData("RemoveCiscoNxosDriver", "cisco_asa,cisco_ios,cisco_xr")]
	[InlineData("RemoveCiscoAsaDriver", "cisco_ios,cisco_nxos,cisco_xr")]
	[InlineData("RemoveCiscoDrivers", "")]
	public void ThePacksAreServedOnlyWhileADriverThatListsTheirPlatformIsRegistered_ForCisco(string removal, string expectedServed)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expectedServed);
		using ServiceProvider provider = HostWithTheCiscoPacksAfter(removal);

		// Act
		string[] served = ServedPlatforms(provider);

		// Assert
		Assert.Equal(expectedServed.Length == 0 ? [] : expectedServed.Split(','), served);
	}

	/// <summary>
	/// Verifies, with the real pack, who reads the IOS pack for each device type of the IOS driver, as a session asks for it: the device types <c>cisco_xe</c> and <c>cisco_ioswlc</c> ask their own platform and then fall back to <c>cisco_ios</c>, which the
	/// pack serves while the IOS driver is registered; with that driver removed the pack is not served for any of them, and the driver of another vendor in the package does not change that.
	/// </summary>
	/// <param name="removal">The removal verb of the Cisco package that is applied to the drivers, or <c>none</c>.</param>
	/// <param name="deviceType">The device type of the IOS driver.</param>
	/// <param name="served">Whether the pack answers a version listing for the device type.</param>
	[Theory]
	[InlineData("none", "cisco_ios", true)]
	[InlineData("none", "cisco_xe", true)]
	[InlineData("none", "cisco_ioswlc", true)]
	[InlineData("RemoveCiscoXrDriver", "cisco_xe", true)]
	[InlineData("RemoveCiscoAsaDriver", "cisco_ioswlc", true)]
	[InlineData("RemoveCiscoIosDriver", "cisco_ios", false)]
	[InlineData("RemoveCiscoIosDriver", "cisco_xe", false)]
	[InlineData("RemoveCiscoIosDriver", "cisco_ioswlc", false)]
	[InlineData("RemoveCiscoDrivers", "cisco_xe", false)]
	public void TheDeviceTypesOfTheIosDriver_ReachThePackOnlyThroughTheRegisteredDriver(string removal, string deviceType, bool served)
	{
		// Arrange
		using ServiceProvider provider = HostWithTheCiscoPacksAfter(removal);

		// Act
		ParseOutcome outcome = VersionForDeviceType(provider, deviceType);

		// Assert
		Assert.Equal(served ? ParseStatus.Parsed : ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for a Cisco platform is information and not a problem, that the host starts, and that the engine that holds the pack answers a command of the
	/// platform, in either order of registration: the packs of the Cisco package are packs of the group as the packs of the other vendor packages are.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	/// <param name="platform">The Cisco platform for which the engine holds a pack.</param>
	[Theory]
	[InlineData(true, "cisco_asa")]
	[InlineData(false, "cisco_asa")]
	[InlineData(true, "cisco_ios")]
	[InlineData(false, "cisco_ios")]
	[InlineData(true, "cisco_nxos")]
	[InlineData(false, "cisco_nxos")]
	[InlineData(true, "cisco_xr")]
	[InlineData(false, "cisco_xr")]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForCisco_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst, string platform)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), builder => UseEngineWithAPack(builder, platform));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", platform, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", AnswerOf(Parse(provider, platform)));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Cisco package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order; the platforms of the package for which the engine
	/// holds no pack are no problem.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	/// <param name="platform">The Cisco platform for which the engine holds a pack.</param>
	[Theory]
	[InlineData(true, "cisco_asa")]
	[InlineData(false, "cisco_asa")]
	[InlineData(true, "cisco_ios")]
	[InlineData(false, "cisco_ios")]
	[InlineData(true, "cisco_nxos")]
	[InlineData(false, "cisco_nxos")]
	[InlineData(true, "cisco_xr")]
	[InlineData(false, "cisco_xr")]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForCisco_AreAProblemThatFailsTheStart(bool textExtractFirst, string platform)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddCiscoTemplates()), builder => UseEngineWithAPack(builder, platform));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key '" + platform + "'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", platform, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies that an entry of the catalog of the Cisco package that names several templates gives the set of all of them, in the order of the catalog, through the provider of a host: the entry for <c>show module</c> of the IOS platform names four templates.
	/// </summary>
	[Fact]
	public void Find_EntryOfThePackWithSeveralTemplates_ReturnsTheSetOfAllOfThem()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddCiscoIosTemplates());
		using ServiceProvider provider = services.BuildServiceProvider();
		ITextExtractTemplateProvider templates = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		LibraryLookup? lookup = templates.Find(IOS, "show module");

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
		Assert.Equal(["cisco_ios_show_module", "cisco_ios_show_module_status", "cisco_ios_show_module_submodule", "cisco_ios_show_module_online_diag"], lookup.Entry.TemplateNames);
		Assert.Equal(4, lookup.Set!.Templates.Count);
		Assert.Equal("cisco_ios_show_module:cisco_ios_show_module_status:cisco_ios_show_module_submodule:cisco_ios_show_module_online_diag", lookup.Set.Name);
	}
}
