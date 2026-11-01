// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Tests of the verbs of the umbrella package on the templates scope: what each verb does to the scope it is called on (it adds or removes the pack of every vendor package of the umbrella, which today are MikroTik, PaloAlto, Juniper, Fortinet, Huawei, Linux, Vyos, Arista and Cisco, whose package holds four packs), that the packs it adds are marked as
/// packs of a group, and how it checks its argument.
/// </summary>
/// <remarks>
/// <para>
/// The engine that implements the templates scope is not a reference of this package, so most tests call the verbs on a recording builder that implements the interface and keeps every call. Two containers that a host builds with <c>AddNetTiller</c>, one with the
/// verbs applied to a recording builder over its service collection and one without, show that the verbs write nothing to the service collection and the feature log themselves. The rule that a pack of a group is not an explicit claim is observed through
/// <see cref="TemplateEngineRegistration.AddTo"/> over two engines that read the format of the pack, as a host registers them.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UmbrellaTemplateVerbsTests
{
	private const string MIKROTIK_OWNER = "GoldBull.NetTiller.Drivers.MikroTik";

	private const string MIKROTIK_PACK = "mikrotik-templates";

	private const string MIKROTIK_PLATFORM = "mikrotik_routeros";

	private const string PALOALTO_OWNER = "GoldBull.NetTiller.Drivers.PaloAlto";

	private const string PALOALTO_PACK = "paloalto-templates";


	private const string PALOALTO_PLATFORM = "paloalto_panos";

	private const string JUNIPER_OWNER = "GoldBull.NetTiller.Drivers.Juniper";

	private const string JUNIPER_PACK = "juniper-templates";

	private const string JUNIPER_PLATFORM = "juniper_junos";

	private const string FORTINET_OWNER = "GoldBull.NetTiller.Drivers.Fortinet";

	private const string FORTINET_PACK = "fortinet-templates";

	private const string FORTINET_PLATFORM = "fortinet";


	private const string HUAWEI_PLATFORM = "huawei_vrp";

	private const string LINUX_OWNER = "GoldBull.NetTiller.Drivers.Linux";

	private const string LINUX_PACK = "linux-templates";

	private const string LINUX_PLATFORM = "linux";

	private const string VYOS_OWNER = "GoldBull.NetTiller.Drivers.Vyos";

	private const string VYOS_PACK = "vyos-templates";

	private const string VYOS_PLATFORM = "vyos";

	private const string VYATTA_VYOS_PLATFORM = "vyatta_vyos";

	private const string BROCADE_VYOS_PLATFORM = "brocade_vyos";

	private const string ARISTA_OWNER = "GoldBull.NetTiller.Drivers.Arista";

	private const string ARISTA_PACK = "arista-templates";

	private const string ARISTA_PLATFORM = "arista_eos";

	private const string CISCO_OWNER = "GoldBull.NetTiller.Drivers.Cisco";

	private const string CISCO_IOS_PACK = "cisco-ios-templates";

	private const string CISCO_IOS_PLATFORM = "cisco_ios";

	private const string CISCO_XR_PACK = "cisco-xr-templates";

	private const string CISCO_XR_PLATFORM = "cisco_xr";

	private const string CISCO_NXOS_PACK = "cisco-nxos-templates";

	private const string CISCO_NXOS_PLATFORM = "cisco_nxos";

	private const string CISCO_ASA_PACK = "cisco-asa-templates";

	private const string CISCO_ASA_PLATFORM = "cisco_asa";

	private const string SEAM = "template-engine";

	// The fixed texts of the two findings about a platform that two engines claim, written out here so that a change of the wording is a deliberate change of this test.
	private const string INFORMATION_TEXT = "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.";

	private const string CLASH_TEXT = "Two registered template engines each hold a template pack for this platform, and only one of them can answer it. Remove the pack from one of the engines, or use one engine for the platform.";

	/// <summary>
	/// Verifies that the verb that adds the default templates adds the pack of each vendor package, the MikroTik pack, the PaloAlto pack, the Juniper pack, the Fortinet pack, the Linux pack, the Vyos pack, the Arista pack and then the four Cisco packs (IOS, IOS XR, NX-OS and ASA), each under the owner of its package, that each Cisco pack serves its own platform only, and returns the builder it was called on.
	/// </summary>
	[Fact]
	public void AddDefaultTemplates_OnABuilder_AddsThePackOfEachVendorPackageAndReturnsTheSameBuilder()
	{
		// Arrange
		RecordingTemplatesBuilder builder = new(new ServiceCollection());

		// Act
		ITemplatesBuilder returned = builder.AddDefaultTemplates();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([(MIKROTIK_OWNER, MIKROTIK_PACK), (PALOALTO_OWNER, PALOALTO_PACK), (JUNIPER_OWNER, JUNIPER_PACK), (FORTINET_OWNER, FORTINET_PACK), (LINUX_OWNER, LINUX_PACK), (VYOS_OWNER, VYOS_PACK), (ARISTA_OWNER, ARISTA_PACK), (CISCO_OWNER, CISCO_IOS_PACK), (CISCO_OWNER, CISCO_XR_PACK), (CISCO_OWNER, CISCO_NXOS_PACK), (CISCO_OWNER, CISCO_ASA_PACK)], builder.AddedPacks.Select(static added => (added.Owner, added.Pack.Id)));
		Assert.Equal([nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack)], builder.Calls);
		Assert.Equal([CISCO_IOS_PLATFORM], builder.AddedPacks[7].Pack.Platforms);
		Assert.Equal([CISCO_XR_PLATFORM], builder.AddedPacks[8].Pack.Platforms);
		Assert.Equal([CISCO_NXOS_PLATFORM], builder.AddedPacks[9].Pack.Platforms);
		Assert.Equal([CISCO_ASA_PLATFORM], builder.AddedPacks[10].Pack.Platforms);
	}

	/// <summary>
	/// Verifies that the verb that removes the default templates removes the pack of each vendor package, the MikroTik pack, the PaloAlto pack, the Juniper pack, the Fortinet pack, the Linux pack, the Vyos pack, the Arista pack and then the four Cisco packs (IOS, IOS XR, NX-OS and ASA), each under the owner of its package, and returns the builder it was called on.
	/// </summary>
	[Fact]
	public void RemoveDefaultTemplates_OnABuilder_RemovesThePackOfEachVendorPackageAndReturnsTheSameBuilder()
	{
		// Arrange
		RecordingTemplatesBuilder builder = new(new ServiceCollection());

		// Act
		ITemplatesBuilder returned = builder.RemoveDefaultTemplates();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([(MIKROTIK_OWNER, MIKROTIK_PACK), (PALOALTO_OWNER, PALOALTO_PACK), (JUNIPER_OWNER, JUNIPER_PACK), (FORTINET_OWNER, FORTINET_PACK), (LINUX_OWNER, LINUX_PACK), (VYOS_OWNER, VYOS_PACK), (ARISTA_OWNER, ARISTA_PACK), (CISCO_OWNER, CISCO_IOS_PACK), (CISCO_OWNER, CISCO_XR_PACK), (CISCO_OWNER, CISCO_NXOS_PACK), (CISCO_OWNER, CISCO_ASA_PACK)], builder.RemovedPacks);
		Assert.Equal([nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack)], builder.Calls);
	}

	/// <summary>
	/// Verifies that the verb that adds the default templates, called twice, adds the same eleven packs twice, which the engine holds once each, and that the verb that adds them followed by the verb that removes them makes the calls in that order.
	/// </summary>
	[Fact]
	public void TheTwoVerbs_CalledInSequence_MakeTheCallsInOrder()
	{
		// Arrange
		RecordingTemplatesBuilder twice = new(new ServiceCollection());
		RecordingTemplatesBuilder addThenRemove = new(new ServiceCollection());

		// Act
		_ = twice.AddDefaultTemplates().AddDefaultTemplates();
		_ = addThenRemove.AddDefaultTemplates().RemoveDefaultTemplates();

		// Assert
		Assert.Equal([nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack)], twice.Calls);
		Assert.Same(twice.AddedPacks[0].Pack, twice.AddedPacks[11].Pack);
		Assert.Same(twice.AddedPacks[1].Pack, twice.AddedPacks[12].Pack);
		Assert.Same(twice.AddedPacks[2].Pack, twice.AddedPacks[13].Pack);
		Assert.Same(twice.AddedPacks[3].Pack, twice.AddedPacks[14].Pack);
		Assert.Same(twice.AddedPacks[4].Pack, twice.AddedPacks[15].Pack);
		Assert.Same(twice.AddedPacks[5].Pack, twice.AddedPacks[16].Pack);
		Assert.Same(twice.AddedPacks[6].Pack, twice.AddedPacks[17].Pack);
		Assert.Same(twice.AddedPacks[7].Pack, twice.AddedPacks[18].Pack);
		Assert.Same(twice.AddedPacks[8].Pack, twice.AddedPacks[19].Pack);
		Assert.Same(twice.AddedPacks[9].Pack, twice.AddedPacks[20].Pack);
		Assert.Same(twice.AddedPacks[10].Pack, twice.AddedPacks[21].Pack);
		Assert.Equal([nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.AddPack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack), nameof(ITemplatesBuilder.RemovePack)], addThenRemove.Calls);
	}

	/// <summary>
	/// Verifies that the verb that adds the default templates leaves the service collection and the feature log of a host as they are without it: the packs it adds are the business of the engine, and the verb writes nothing of its own.
	/// </summary>
	[Fact]
	public void AddDefaultTemplates_OnAHost_LeavesTheServicesAndTheFeatureLogUnchanged() => AssertLeavesTheHostUnchanged(static templates => templates.AddDefaultTemplates());

	/// <summary>
	/// Verifies that the verb that removes the default templates leaves the service collection and the feature log of a host as they are without it.
	/// </summary>
	[Fact]
	public void RemoveDefaultTemplates_OnAHost_LeavesTheServicesAndTheFeatureLogUnchanged() => AssertLeavesTheHostUnchanged(static templates => templates.RemoveDefaultTemplates());

	/// <summary>
	/// Verifies that the verb that adds the default templates checks its argument first and names it.
	/// </summary>
	[Fact]
	public void AddDefaultTemplates_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaTemplateExtensions.AddDefaultTemplates(null!));

		// Assert
		Assert.Equal("templates", error.ParamName);
	}

	/// <summary>
	/// Verifies that the verb that removes the default templates checks its argument first and names it.
	/// </summary>
	[Fact]
	public void RemoveDefaultTemplates_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaTemplateExtensions.RemoveDefaultTemplates(null!));

		// Assert
		Assert.Equal("templates", error.ParamName);
	}

	/// <summary>
	/// Verifies, for the pack of each vendor package (MikroTik, PaloAlto, Juniper, Fortinet, Huawei, Linux, Vyos, the last for each of its three names, Arista and the four packs of Cisco), for the ways that two engines of a host can get the pack and for both orders of registration, what is written for the platform that the two engines share: the verb of the umbrella
	/// on both is information (the pack is a pack of a group on both), the verb of the umbrella on one and the verb of the vendor package on the other is information, and the verb of the vendor package on both is a problem, because the host asked both engines
	/// for the pack by name.
	/// </summary>
	/// <param name="platform">The platform of the vendor package that the two engines share.</param>
	/// <param name="firstGroup">Whether the first engine got the pack from the verb of the umbrella; otherwise from the verb of the vendor package.</param>
	/// <param name="secondGroup">Whether the second engine got the pack from the verb of the umbrella.</param>
	/// <param name="severity">The severity of the one finding that is written for the platform.</param>
	[Theory]
	[InlineData(MIKROTIK_PLATFORM, true, true, "Information")]
	[InlineData(MIKROTIK_PLATFORM, true, false, "Information")]
	[InlineData(MIKROTIK_PLATFORM, false, true, "Information")]
	[InlineData(MIKROTIK_PLATFORM, false, false, "Problem")]
	[InlineData(PALOALTO_PLATFORM, true, true, "Information")]
	[InlineData(PALOALTO_PLATFORM, true, false, "Information")]
	[InlineData(PALOALTO_PLATFORM, false, true, "Information")]
	[InlineData(PALOALTO_PLATFORM, false, false, "Problem")]
	[InlineData(JUNIPER_PLATFORM, true, true, "Information")]
	[InlineData(JUNIPER_PLATFORM, true, false, "Information")]
	[InlineData(JUNIPER_PLATFORM, false, true, "Information")]
	[InlineData(JUNIPER_PLATFORM, false, false, "Problem")]
	[InlineData(FORTINET_PLATFORM, true, true, "Information")]
	[InlineData(FORTINET_PLATFORM, true, false, "Information")]
	[InlineData(FORTINET_PLATFORM, false, true, "Information")]
	[InlineData(FORTINET_PLATFORM, false, false, "Problem")]
	[InlineData(HUAWEI_PLATFORM, false, false, "Problem")]
	[InlineData(LINUX_PLATFORM, true, true, "Information")]
	[InlineData(LINUX_PLATFORM, true, false, "Information")]
	[InlineData(LINUX_PLATFORM, false, true, "Information")]
	[InlineData(LINUX_PLATFORM, false, false, "Problem")]
	[InlineData(VYOS_PLATFORM, true, true, "Information")]
	[InlineData(VYOS_PLATFORM, true, false, "Information")]
	[InlineData(VYOS_PLATFORM, false, true, "Information")]
	[InlineData(VYOS_PLATFORM, false, false, "Problem")]
	[InlineData(VYATTA_VYOS_PLATFORM, true, true, "Information")]
	[InlineData(VYATTA_VYOS_PLATFORM, true, false, "Information")]
	[InlineData(VYATTA_VYOS_PLATFORM, false, true, "Information")]
	[InlineData(VYATTA_VYOS_PLATFORM, false, false, "Problem")]
	[InlineData(BROCADE_VYOS_PLATFORM, true, true, "Information")]
	[InlineData(BROCADE_VYOS_PLATFORM, true, false, "Information")]
	[InlineData(BROCADE_VYOS_PLATFORM, false, true, "Information")]
	[InlineData(BROCADE_VYOS_PLATFORM, false, false, "Problem")]
	[InlineData(ARISTA_PLATFORM, true, true, "Information")]
	[InlineData(ARISTA_PLATFORM, true, false, "Information")]
	[InlineData(ARISTA_PLATFORM, false, true, "Information")]
	[InlineData(ARISTA_PLATFORM, false, false, "Problem")]
	[InlineData(CISCO_IOS_PLATFORM, true, true, "Information")]
	[InlineData(CISCO_IOS_PLATFORM, true, false, "Information")]
	[InlineData(CISCO_IOS_PLATFORM, false, true, "Information")]
	[InlineData(CISCO_IOS_PLATFORM, false, false, "Problem")]
	[InlineData(CISCO_XR_PLATFORM, true, true, "Information")]
	[InlineData(CISCO_XR_PLATFORM, true, false, "Information")]
	[InlineData(CISCO_XR_PLATFORM, false, true, "Information")]
	[InlineData(CISCO_XR_PLATFORM, false, false, "Problem")]
	[InlineData(CISCO_NXOS_PLATFORM, true, true, "Information")]
	[InlineData(CISCO_NXOS_PLATFORM, true, false, "Information")]
	[InlineData(CISCO_NXOS_PLATFORM, false, true, "Information")]
	[InlineData(CISCO_NXOS_PLATFORM, false, false, "Problem")]
	[InlineData(CISCO_ASA_PLATFORM, true, true, "Information")]
	[InlineData(CISCO_ASA_PLATFORM, true, false, "Information")]
	[InlineData(CISCO_ASA_PLATFORM, false, true, "Information")]
	[InlineData(CISCO_ASA_PLATFORM, false, false, "Problem")]
	public void TwoEngines_ThatReadThePackOfAVendorPackage_AreSettledByWhetherTheUmbrellaOrThePackageAddedIt(string platform, bool firstGroup, bool secondGroup, string severity)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();

		// Act
		Register(services, "Contoso.First", platform, firstGroup);
		Register(services, "Contoso.Second", platform, secondGroup);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureSeverity expected = severity == "Problem" ? FeatureSeverity.Problem : FeatureSeverity.Information;
		Assert.Equal(
			new FeatureFinding(SEAM, platform, null, expected, expected == FeatureSeverity.Problem ? CLASH_TEXT : INFORMATION_TEXT, "GoldBull.NetTiller.Core"),
			Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Seam == SEAM));
	}

	// An engine of the format of TextExtract, called by its owner, over a scope that holds the packs the way the umbrella puts them there (all the packs), or the pack of the one vendor package that owns the platform the way its verb puts it there.
	private static void Register(IServiceCollection services, string owner, string platform, bool group)
	{
		EngineScope scope = new(services);
		if (group)
		{
			_ = scope.AddDefaultTemplates();
		}
		else if (string.Equals(platform, PALOALTO_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddPaloAltoTemplates();
		}
		else if (string.Equals(platform, JUNIPER_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddJuniperTemplates();
		}
		else if (string.Equals(platform, FORTINET_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddFortinetTemplates();
		}
		else if (string.Equals(platform, HUAWEI_PLATFORM, StringComparison.Ordinal))
		{
#pragma warning disable GBNP0001 // The test calls the verb of an experimental package.
			_ = scope.AddHuaweiTemplates();
#pragma warning restore GBNP0001
		}
		else if (string.Equals(platform, LINUX_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddLinuxTemplates();
		}
		else if (string.Equals(platform, VYOS_PLATFORM, StringComparison.Ordinal) || string.Equals(platform, VYATTA_VYOS_PLATFORM, StringComparison.Ordinal) || string.Equals(platform, BROCADE_VYOS_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddVyosTemplates();
		}
		else if (string.Equals(platform, ARISTA_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddAristaTemplates();
		}
		else if (string.Equals(platform, CISCO_IOS_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddCiscoIosTemplates();
		}
		else if (string.Equals(platform, CISCO_XR_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddCiscoXrTemplates();
		}
		else if (string.Equals(platform, CISCO_NXOS_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddCiscoNxosTemplates();
		}
		else if (string.Equals(platform, CISCO_ASA_PLATFORM, StringComparison.Ordinal))
		{
			_ = scope.AddCiscoAsaTemplates();
		}
		else
		{
			_ = scope.AddMikroTikTemplates();
		}

		new TemplateEngineRegistration("textextract", [platform], owner, static _ => new StubParser()).AddTo(scope, scope.Packs);
	}

	private static void AssertLeavesTheHostUnchanged(Func<ITemplatesBuilder, ITemplatesBuilder> verbs)
	{
		// Arrange
		HostView plain = BuildHost(null);

		// Act
		HostView withVerbs = BuildHost(verbs);

		// Assert
		Assert.NotEmpty(plain.History);
		Assert.True(plain.ServiceCount > 0);
		Assert.Equal(plain.ServiceCount, withVerbs.ServiceCount);
		Assert.Equal(plain.History, withVerbs.History);
	}

	// What a host exposes through public members: the number of descriptors of its service collection, and the records of the feature log of the container that it builds.
	private static HostView BuildHost(Func<ITemplatesBuilder, ITemplatesBuilder>? verbs)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		if (verbs is not null)
		{
			_ = verbs(new RecordingTemplatesBuilder(services));
		}

		int serviceCount = services.Count;
		using ServiceProvider provider = services.BuildServiceProvider();
		return new HostView(serviceCount, [.. provider.GetRequiredService<FeatureCatalog>().History]);
	}

	private sealed record HostView(int ServiceCount, IReadOnlyList<FeatureRecord> History);

	// A parser that no test asks: the engines of these tests are registered for what they claim, not for what they answer.
	private sealed class StubParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => new(ParseStatus.TemplateNotFound, []);
	}

	// A scope of an engine that reads the format of TextExtract and holds the packs that are added to it.
	private sealed class EngineScope(IServiceCollection services) : ITemplatesBuilder
	{
		public List<TemplatePack> Packs { get; } = [];

		public IServiceCollection Services { get; } = services;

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

	// A builder that records the name of every member that is used on it and what the operations were given, and changes nothing.
	private sealed class RecordingTemplatesBuilder(IServiceCollection services) : ITemplatesBuilder
	{
		public List<string> Calls { get; } = [];

		public List<(string Owner, TemplatePack Pack)> AddedPacks { get; } = [];

		public List<(string Owner, string PackId)> RemovedPacks { get; } = [];

		public IServiceCollection Services
		{
			get
			{
				Calls.Add(nameof(Services));
				return services;
			}
		}

		public string? Name
		{
			get
			{
				Calls.Add(nameof(Name));
				return null;
			}
		}

		public IReadOnlyCollection<string> ReadableFormats
		{
			get
			{
				Calls.Add(nameof(ReadableFormats));
				return [];
			}
		}

		public ITemplatesBuilder AddPack(string owner, TemplatePack pack)
		{
			Calls.Add(nameof(AddPack));
			AddedPacks.Add((owner, pack));
			return this;
		}

		public ITemplatesBuilder RemovePack(string owner, string packId)
		{
			Calls.Add(nameof(RemovePack));
			RemovedPacks.Add((owner, packId));
			return this;
		}

		public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content)
		{
			Calls.Add(nameof(UpdateTemplate));
			return this;
		}

		public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName)
		{
			Calls.Add(nameof(RemoveTemplate));
			return this;
		}
	}
}
