// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests, through a real host, that a template pack serves a platform only while some registered device type lists it: removing a driver stops the packs of its platform, a platform that only the fallback list of a registered driver
/// names is still served, and the template directory and the named templates are not filtered.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PackReachabilityHostTests : IDisposable
{
	private const string OWNER = "Contoso.Templates";
	private const string ASA = "cisco_asa";
	private const string PACK_COMMAND = "show pack";
	private const string DIRECTORY_COMMAND = "show dir";
	private const string FALLBACK_DEVICE_TYPE = "acme_os";
	private const string FALLBACK_PLATFORM = "acme_base";

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private static CountingTemplateSource LabelledSource(string label, string platform, string command) =>
		Source(Catalog((platform, command, label + "_t")), new Dictionary<string, string> { [label + "_t"] = Identified(label) });

	private static ServiceProvider Host(IReadOnlyList<TemplatePack> packs, Action<IDriversBuilder>? drivers, string? directory = null)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (drivers is not null)
		{
			_ = builder.ConfigureDrivers(drivers);
		}

		_ = builder.UseTextExtractTemplates(
			templates =>
			{
				foreach (TemplatePack pack in packs)
				{
					_ = templates.AddPack(OWNER, pack);
				}
			},
			options => options.TemplateDirectory = directory);
		return services.BuildServiceProvider();
	}

	private static void WithFallbackDriver(IDriversBuilder drivers, bool removeIt)
	{
		_ = drivers.AddDriver(FallbackDriver.Platform, static () => new FallbackDriver());
		if (removeIt)
		{
			_ = drivers.RemoveDriver(FALLBACK_DEVICE_TYPE);
		}
	}

	private static ParseOutcome ParseOn(ServiceProvider provider, string platform, string command) => provider.GetRequiredService<ICliOutputParser>().TryParse(platform, command, "x\n");

	/// <summary>
	/// A pack of a platform stops being served when the driver of the platform is removed, while a template directory for the same platform keeps being served: the directory has the command <c>show dir</c> and the pack
	/// <c>show pack</c>, each with a label of its own.
	/// </summary>
	/// <param name="removeDriver">Whether the driver of the platform is removed.</param>
	/// <param name="expectedPackStatus">The status of the command that only the pack holds.</param>
	[Theory]
	[InlineData(false, ParseStatus.Parsed)]
	[InlineData(true, ParseStatus.TemplateNotFound)]
	public void Parse_AfterRemovingTheDriver_ThePackIsNotServedAndTheDirectoryStillIs(bool removeDriver, ParseStatus expectedPackStatus)
	{
		// Arrange
		string directory = _directory.WriteCollection(Catalog((ASA, DIRECTORY_COMMAND, "dir_t")), new Dictionary<string, string> { ["dir_t"] = Identified("dir") });
		TemplatePack pack = Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA);
		using ServiceProvider provider = Host([pack], drivers =>
		{
			if (removeDriver)
			{
				_ = drivers.RemoveDriver(ASA);
			}
		}, directory);
		Assert.Equal(!removeDriver, provider.GetRequiredService<DeviceDriverRegistry>().IsSupported(ASA));

		// Act
		ParseOutcome byPack = ParseOn(provider, ASA, PACK_COMMAND);
		ParseOutcome byDirectory = ParseOn(provider, ASA, DIRECTORY_COMMAND);

		// Assert
		Assert.Equal(expectedPackStatus, byPack.Status);
		if (expectedPackStatus == ParseStatus.Parsed)
		{
			Assert.Equal("pack", LabelOf(byPack));
		}

		Assert.Equal("dir", LabelOf(byDirectory));
	}

	/// <summary>A pack that is not served is not read: no resource of its source is opened and the names of the source are not read, so the unreachable pack costs nothing.</summary>
	[Fact]
	public void Parse_AfterRemovingTheDriver_TheSourceOfThePackIsNotTouched()
	{
		// Arrange
		CountingTemplateSource source = LabelledSource("pack", ASA, PACK_COMMAND);
		using ServiceProvider provider = Host([Pack("asa-pack", source, ASA)], static drivers => drivers.RemoveDriver(ASA));

		// Act
		ParseOutcome outcome = ParseOn(provider, ASA, PACK_COMMAND);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(source.Opened);
		Assert.Equal(0, source.NameReads);
	}

	/// <summary>A pack that declares a platform no registered device type lists is never served, and its source is not read.</summary>
	[Fact]
	public void Parse_PackOfAPlatformNoDriverLists_IsNeverServed()
	{
		// Arrange
		CountingTemplateSource source = LabelledSource("pack", "nobody_os", PACK_COMMAND);
		using ServiceProvider provider = Host([Pack("nobody-pack", source, "nobody_os")], null);
		Assert.DoesNotContain("nobody_os", provider.GetRequiredService<DeviceDriverRegistry>().DeviceTypes);

		// Act
		ParseOutcome outcome = ParseOn(provider, "nobody_os", PACK_COMMAND);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(source.Opened);
	}

	/// <summary>
	/// A platform that no device type is registered under but that the fallback list of a registered driver names is still served; it stops when that driver is removed. The platform <c>acme_base</c> is the fallback of the
	/// device type <c>acme_os</c> and the name of no device type.
	/// </summary>
	/// <param name="removeTheDriverThatListsIt">Whether the driver that lists the fallback is removed.</param>
	/// <param name="expectedStatus">The status of a command that only the pack of the fallback platform holds.</param>
	[Theory]
	[InlineData(false, ParseStatus.Parsed)]
	[InlineData(true, ParseStatus.TemplateNotFound)]
	public void Parse_FallbackPlatform_IsServedWhileAnyRegisteredDriverListsIt(bool removeTheDriverThatListsIt, ParseStatus expectedStatus)
	{
		// Arrange
		TemplatePack pack = Pack("base-pack", LabelledSource("pack", FALLBACK_PLATFORM, PACK_COMMAND), FALLBACK_PLATFORM);
		using ServiceProvider provider = Host([pack], drivers => WithFallbackDriver(drivers, removeTheDriverThatListsIt));
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		Assert.False(registry.IsSupported(FALLBACK_PLATFORM));
		Assert.Equal(!removeTheDriverThatListsIt, registry.IsSupported(FALLBACK_DEVICE_TYPE));
		if (!removeTheDriverThatListsIt)
		{
			Assert.Equal([FALLBACK_DEVICE_TYPE, FALLBACK_PLATFORM], registry.Resolve(FALLBACK_DEVICE_TYPE).GetTemplatePlatforms(FALLBACK_DEVICE_TYPE));
		}

		// Act
		ParseOutcome outcome = ParseOn(provider, FALLBACK_PLATFORM, PACK_COMMAND);

		// Assert
		Assert.Equal(expectedStatus, outcome.Status);
	}

	/// <summary>
	/// A fallback platform that two registered drivers list is still served when one of them is removed, and stops only when the last lister is removed: the platform is listed while any driver lists it. The device types
	/// <c>acme_os</c> and <c>acme_two</c> both name <c>acme_base</c> as a fallback, and <c>acme_os</c> is removed in both rows.
	/// </summary>
	/// <param name="removeTheOtherLister">Whether the second driver that lists the fallback is removed too.</param>
	/// <param name="expectedStatus">The status of a command that only the pack of the fallback platform holds.</param>
	[Theory]
	[InlineData(false, ParseStatus.Parsed)]
	[InlineData(true, ParseStatus.TemplateNotFound)]
	public void Parse_FallbackPlatformListedByTwoDrivers_IsServedUntilTheLastListerIsRemoved(bool removeTheOtherLister, ParseStatus expectedStatus)
	{
		// Arrange
		PlatformDescriptor other = new() { Name = "acme_two", TemplateFallbackPlatforms = [FALLBACK_PLATFORM] };
		TemplatePack pack = Pack("base-pack", LabelledSource("pack", FALLBACK_PLATFORM, PACK_COMMAND), FALLBACK_PLATFORM);
		using ServiceProvider provider = Host([pack], drivers =>
		{
			_ = drivers.AddDriver(FallbackDriver.Platform, static () => new FallbackDriver()).AddDriver(other, () => new ListingDrivers.ListingDriver(other)).RemoveDriver(FALLBACK_DEVICE_TYPE);
			if (removeTheOtherLister)
			{
				_ = drivers.RemoveDriver("acme_two");
			}
		});
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		Assert.False(registry.IsSupported(FALLBACK_DEVICE_TYPE));
		Assert.Equal(!removeTheOtherLister, registry.IsSupported("acme_two"));

		// Act
		ParseOutcome outcome = ParseOn(provider, FALLBACK_PLATFORM, PACK_COMMAND);

		// Assert
		Assert.Equal(expectedStatus, outcome.Status);
	}

	/// <summary>A driver removed and added again serves its pack again: the filter reads the drivers of the container, not a state that the removal left behind.</summary>
	[Fact]
	public void Parse_AfterRemovingAndAddingTheDriverAgain_ThePackIsServedAgain()
	{
		// Arrange
		TemplatePack pack = Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA);
		PlatformDescriptor asa = AllDrivers.Registry.TryGetPlatform(ASA, out PlatformDescriptor? platform) ? platform : throw new InvalidOperationException("The registry of every driver holds no cisco_asa.");
		using ServiceProvider provider = Host([pack], drivers => drivers.RemoveDriver(ASA).AddDriver(asa, static () => AllDrivers.Registry.Resolve(ASA)));
		Assert.True(provider.GetRequiredService<DeviceDriverRegistry>().IsSupported(ASA));

		// Act
		ParseOutcome outcome = ParseOn(provider, ASA, PACK_COMMAND);

		// Assert
		Assert.Equal("pack", LabelOf(outcome));
	}

	/// <summary>A device type whose driver cannot be created lists no platform, and the platforms of the other drivers are still served: one broken driver does not stop every pack.</summary>
	[Fact]
	public void Parse_WhenADriverCannotBeCreated_ItListsNothingAndTheOthersAreStillServed()
	{
		// Arrange
		TemplatePack asaPack = Pack("asa-pack", LabelledSource("asa", ASA, PACK_COMMAND), ASA);
		TemplatePack boomPack = Pack("boom-pack", LabelledSource("boom", "boom_os", PACK_COMMAND), "boom_os");
		using ServiceProvider provider = Host([asaPack, boomPack], static drivers => drivers.AddDriver(new PlatformDescriptor { Name = "boom_os" }, static () => throw new ArgumentException("The driver cannot be created.")));
		Assert.Contains("boom_os", provider.GetRequiredService<DeviceDriverRegistry>().DeviceTypes);

		// Act
		ParseOutcome served = ParseOn(provider, ASA, PACK_COMMAND);
		ParseOutcome broken = ParseOn(provider, "boom_os", PACK_COMMAND);

		// Assert
		Assert.Equal("asa", LabelOf(served));
		Assert.Equal(ParseStatus.TemplateNotFound, broken.Status);
	}

	/// <summary>A template that is asked for by name is answered by a pack whose platform is no longer served: the filter applies to the lookups by platform and command only.</summary>
	[Fact]
	public void Parse_NamedTemplateOfAPackWhosePlatformIsGone_IsStillAnswered()
	{
		// Arrange
		using ServiceProvider provider = Host([Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA)], static drivers => drivers.RemoveDriver(ASA));
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome byName = parser.TryParse(ASA, PACK_COMMAND, "x\n", hostname: null, templateName: "pack_t", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome byLookup = parser.TryParse(ASA, PACK_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("pack", LabelOf(byName));
		Assert.Equal(ParseStatus.TemplateNotFound, byLookup.Status);
	}

	/// <summary>Every platform of the templates that ship with NetTiller, which are the packs of the vendors, is listed by the default drivers, so the packs of the vendors, which declare those platforms, are served in a host that has them.</summary>
	/// <param name="platform">A platform of the templates that ship with NetTiller.</param>
	[Theory]
	[InlineData("arista_eos")]
	[InlineData("brocade_vyos")]
	[InlineData("cisco_asa")]
	[InlineData("cisco_ios")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_xr")]
	[InlineData("fortinet")]
	[InlineData("huawei_vrp")]
	[InlineData("juniper_junos")]
	[InlineData("linux")]
	[InlineData("mikrotik_routeros")]
	[InlineData("paloalto_panos")]
	[InlineData("vyatta_vyos")]
	[InlineData("vyos")]
	public void Parse_EveryPlatformOfTheShippedTemplates_IsListedByTheDefaultDrivers(string platform)
	{
		// Arrange
		using ServiceProvider provider = Host([Pack("platform-pack", LabelledSource("pack", platform, PACK_COMMAND), platform)], null);

		// Act
		ParseOutcome outcome = ParseOn(provider, platform, PACK_COMMAND);

		// Assert
		Assert.Equal("pack", LabelOf(outcome));
	}

	/// <summary>
	/// A keyed credential domain that adds a provider of its own is composed over the same sources, and the drivers belong to the whole container, so a driver that is removed through the builder of the domain stops the pack for the
	/// default domain and for the keyed one alike.
	/// </summary>
	/// <param name="removeDriver">Whether the driver is removed.</param>
	/// <param name="expectedStatus">The status of the command that only the pack holds, in both domains.</param>
	[Theory]
	[InlineData(false, ParseStatus.Parsed)]
	[InlineData(true, ParseStatus.TemplateNotFound)]
	public void Parse_KeyedDomain_FollowsTheOneDriverSetOfTheContainer(bool removeDriver, ParseStatus expectedStatus)
	{
		// Arrange
		ServiceCollection services = [];
		TemplatePack pack = Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA);
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(templates => templates.AddPack(OWNER, pack));
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		_ = lab.ConfigureDrivers(drivers =>
		{
			if (removeDriver)
			{
				_ = drivers.RemoveDriver(ASA);
			}
		});
		_ = lab.AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);
		Assert.IsType<TextExtractCliOutputParser>(provider.GetKeyedService<ICliOutputParser>(LAB));

		// Act
		ParseOutcome inDefault = ParserOf(provider, null).TryParse(ASA, PACK_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome inLab = ParserOf(provider, LAB).TryParse(ASA, PACK_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expectedStatus, inDefault.Status);
		Assert.Equal(expectedStatus, inLab.Status);
	}

	/// <summary>
	/// The structured chain of NetTiller asks the platforms of a device type, the fallbacks included: a pack that declares only the fallback platform is served through the chain for the device type of the driver that lists it, and
	/// is not reached once that driver is removed (the device type is then unknown and is asked alone, under its own name).
	/// </summary>
	/// <param name="removeTheDriverThatListsIt">Whether the driver that lists the fallback is removed.</param>
	/// <param name="expectedStatus">The status of the structured outcome.</param>
	[Theory]
	[InlineData(false, StructuredParseStatus.Parsed)]
	[InlineData(true, StructuredParseStatus.NotFound)]
	public void StructuredChain_PackOfAFallbackPlatform_FollowsTheDriverThatListsIt(bool removeTheDriverThatListsIt, StructuredParseStatus expectedStatus)
	{
		// Arrange
		TemplatePack pack = Pack("base-pack", LabelledSource("pack", FALLBACK_PLATFORM, PACK_COMMAND), FALLBACK_PLATFORM);
		using ServiceProvider provider = Host([pack], drivers => WithFallbackDriver(drivers, removeTheDriverThatListsIt));
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse(FALLBACK_DEVICE_TYPE, PACK_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expectedStatus, outcome.Status);
	}

	/// <summary>
	/// A device type that no driver is registered under is asked alone, under its own name, and a pack that declares that name does not serve it: the pack of the device type itself is served through the chain only while a driver is
	/// registered for it.
	/// </summary>
	/// <param name="removeTheDriver">Whether the driver of the device type is removed.</param>
	/// <param name="expectedStatus">The status of the structured outcome.</param>
	[Theory]
	[InlineData(false, StructuredParseStatus.Parsed)]
	[InlineData(true, StructuredParseStatus.NotFound)]
	public void StructuredChain_PackOfTheDeviceTypeItself_IsServedOnlyWhileADriverIsRegisteredForIt(bool removeTheDriver, StructuredParseStatus expectedStatus)
	{
		// Arrange
		TemplatePack pack = Pack("acme-pack", LabelledSource("pack", FALLBACK_DEVICE_TYPE, PACK_COMMAND), FALLBACK_DEVICE_TYPE);
		using ServiceProvider provider = Host([pack], drivers => WithFallbackDriver(drivers, removeTheDriver));
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse(FALLBACK_DEVICE_TYPE, PACK_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expectedStatus, outcome.Status);
	}

	/// <summary>
	/// The providers of the options and the providers that were added with <c>AddTemplateProvider</c> are not filtered by the drivers: they answer a platform that no registered device type lists, as the template directory does, while
	/// a pack of that platform is not served.
	/// </summary>
	[Fact]
	public void Parse_ProvidersOfTheOptionsAndAddedProviders_AreAskedForAPlatformNoDriverLists()
	{
		// Arrange
		const string UNLISTED = "nobody_os";
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(
				templates => templates.AddPack(OWNER, Pack("nobody-pack", LabelledSource("pack", UNLISTED, PACK_COMMAND), UNLISTED)),
				static options => options.Providers.Add(Identifying("opt", UNLISTED, FIRST_COMMAND)))
			.AddTemplateProvider(Identifying("added", UNLISTED, SECOND_COMMAND));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.DoesNotContain(UNLISTED, provider.GetRequiredService<DeviceDriverRegistry>().DeviceTypes);

		// Act
		ParseOutcome byOptions = ParseOn(provider, UNLISTED, FIRST_COMMAND);
		ParseOutcome byAdded = ParseOn(provider, UNLISTED, SECOND_COMMAND);
		ParseOutcome byPack = ParseOn(provider, UNLISTED, PACK_COMMAND);

		// Assert
		Assert.Equal("opt", LabelOf(byOptions));
		Assert.Equal("added", LabelOf(byAdded));
		Assert.Equal(ParseStatus.TemplateNotFound, byPack.Status);
	}

	private sealed class FallbackDriver() : DeviceDriver(Platform)
	{
		internal static PlatformDescriptor Platform { get; } = new() { Name = FALLBACK_DEVICE_TYPE, TemplateFallbackPlatforms = [FALLBACK_PLATFORM] };
	}
}
