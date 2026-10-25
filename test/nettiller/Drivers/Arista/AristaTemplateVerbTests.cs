// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of the verbs of the Arista package on the templates scope: the pack that the add verb puts on the scope (its id, platform, format and the resources it reads), the content of those resources, the platform that the driver reads it for, and the calls that the
/// other verbs make on the scope.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests call the verbs on a recording scope that implements <see cref="ITemplatesBuilder"/> and read the pack through the public surface of NetTiller.Core, the source of its variant. The pack holds the templates
/// of the platform <c>arista_eos</c>, which is also the template platform that the driver lists for its device type.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaTemplateVerbTests
{
	private const string OWNER = "GoldBull.NetTiller.Drivers.Arista";

	private const string PLATFORM = "arista_eos";

	private const string PACK_ID = "arista-templates";

	private const string TEMPLATE_EXTENSION = ".textextract";

	// The 47 templates as they were in the shared bundle before they moved into this package: the file name and the SHA-256 of the file in lower-case hex, in ordinal order of the file name. Fixed literals, so a change of a template changes its digest
	// and fails the test.
	private static readonly (string Name, string Sha256)[] _templates =
	[
		("arista_eos_bash_df_-h.textextract", "c457184c30a89da341264483ed62ef8ac831bb74e33e41289bc482e71588024a"),
		("arista_eos_dir.textextract", "bc1bb2f4d8281a70b743ea3596ff6cc827e3103e422cffed40b6b76d25dcc354"),
		("arista_eos_show_boot-config.textextract", "070d37d20e0d4fb6545a044b5a19939e3346d47e972041481d9bc8d7b5fbfa3a"),
		("arista_eos_show_clock.textextract", "78902ba588405a7ffc893c420bfca97a9dde04c2ae6b225d5ce531c53fc58652"),
		("arista_eos_show_environment_cooling.textextract", "834fdd899446d314384caee57f821474dc54f708973129793543f6046873812b"),
		("arista_eos_show_environment_power.textextract", "442df30c78e7613ba271667aa6266240553fc7f7c84b13140ff33496bd83fe7a"),
		("arista_eos_show_environment_temperature.textextract", "e5a326519f26876421d4a70c16066f2441b700b64a2cf57f311977b40ab44080"),
		("arista_eos_show_hostname.textextract", "307f862e54cb864cd5333615634492d3ed52d9cbbd7f6977d8e165494fd58833"),
		("arista_eos_show_interfaces.textextract", "38e6fca9cf2dee028fb9248625face0cb21769968d902b07c256a3c53a8b93db"),
		("arista_eos_show_interfaces_description.textextract", "3b561a63a19c38a9e24111ff43d001724ecc6838a6aa5cb80d5b44d0e9d53f30"),
		("arista_eos_show_interfaces_status.textextract", "6caf033be1226d0292864360e9656861f4ef209e187aa84a741211678f9beffe"),
		("arista_eos_show_interfaces_transceiver.textextract", "4972c3005a57fb22e16236ca293d50bdc44728e7ab943e7147644256a08cb785"),
		("arista_eos_show_interfaces_transceiver_detail.textextract", "9938ebd2ebc17cce2a26f7c66046f82e5a37feb38d2d8dae0dc6a2f32506aa77"),
		("arista_eos_show_interfaces_transceiver_hardware.textextract", "b7014ce0cd331964adcd222f46338fa4ca91a6fe636141bb9cc59bf37c7a7878"),
		("arista_eos_show_inventory.textextract", "a711a87fc1814ef15c2e240defe716fd6264681dc650d8405b51942bae838c54"),
		("arista_eos_show_ip_access-lists.textextract", "e22b8015ec89f5292b9d59d4170af83f3d01bbd95302304a364ceca314e5c2b8"),
		("arista_eos_show_ip_arp.textextract", "88e266aaca68d0033c764b3ba4c4e923dd04a7f1dfc3366d3259acb473d03ddc"),
		("arista_eos_show_ip_bgp.textextract", "689fe9d5ccbd097ee50496588e552a5e35d1a5e9826f744129d45dbe6809f39c"),
		("arista_eos_show_ip_bgp_detail.textextract", "90c2f2eceaf15fce75b6c19a6b9f8c6cc5ac17033753059b15a43b025b96132f"),
		("arista_eos_show_ip_bgp_summary.textextract", "4e67918a2fd1745e69ff5e5ece54407490ff4e8e4ebba3db003e62235533e5e8"),
		("arista_eos_show_ip_helper-address.textextract", "6ee59e2a13797f6dd4e85c94a4a5a7ca735853e1200c717634ecdb315c43be4d"),
		("arista_eos_show_ip_interface_brief.textextract", "52c9ab3a3656403b1c8dbca7fd2af307dcac67ef627a7f1804e52e96f937afa4"),
		("arista_eos_show_ip_mroute_vrf_all_detail.textextract", "b0ebbd6d50887572f7694eae14e83a614688dd9f7a486ffe4e8cc149ceeb9d9d"),
		("arista_eos_show_ip_ospf_database.textextract", "218f451474062754fa24b3d1d3126df1a0271e84aefa2950d247f0a65d6e8732"),
		("arista_eos_show_ip_ospf_interface_brief.textextract", "09a1d7d05897414205cb24093ef172395cd9f0de6a07b887f8a273689d4ab2af"),
		("arista_eos_show_ip_ospf_neighbor.textextract", "67efaa86e29fa67fc648ecce1adfe868c7315b624f917444ffec4075268e445f"),
		("arista_eos_show_ip_ospf_summary.textextract", "51648be92bdd263e6940619f9f411b2106788411a2f1335bc0dfb0f25bc38bd5"),
		("arista_eos_show_ip_route.textextract", "48d63d9312cc38e84c4ec192e259f93c75e8f7573bea62c0d003dc2cc9a09909"),
		("arista_eos_show_ipv6_bgp_summary.textextract", "48d7820753f67980cdccee62a13e315501358d7cd79f57913b93ff1fae7ac369"),
		("arista_eos_show_isis_neighbors.textextract", "43b6c4e57383c44abba67cb33659af111a50e693cc13e74b9efb369e2fc70bcc"),
		("arista_eos_show_lldp_neighbors.textextract", "7ca8677094618da47d06097e24fccb5b8516eafef42600a4391973e388519df5"),
		("arista_eos_show_lldp_neighbors_detail.textextract", "5e209851d952fab4e59d62586ef445b4ef941f4adeed9520cd55922cf988ff32"),
		("arista_eos_show_mac_address-table.textextract", "9d0c4278dc5fa10d85d7d41fe33f65bd0d71d60bd8b48eb0aab73dcfe7bb8dd0"),
		("arista_eos_show_mac_security_interface.textextract", "b96600f0733736d64af6445d41f2d91ceb48ccd3a9060ab063a44864920dce71"),
		("arista_eos_show_mac_security_mka_counters.textextract", "db2a96aacdff08faa0f41c8f0243907757499d0901aade6d831dbd4575ed225e"),
		("arista_eos_show_mac_security_participants_detail.textextract", "3f42c505fbae16db952e51c695ef2358425cadc1a22a5b49b77015ee089fc80a"),
		("arista_eos_show_mlag.textextract", "ee6b4dbf3d4a08431f4de94acc7efc8c1c741d38cd805bffccab6fe3f53c3718"),
		("arista_eos_show_module.textextract", "aaca5ccd2be047a2dab96a9230e93a70b9056d6b482e8ff3e24ea0ee4952f66a"),
		("arista_eos_show_pim_ipv4_interface.textextract", "fa85e1cfa72c71dba1e20c811ed8fd56007baf93ba3302f789c3a6d84d699c6c"),
		("arista_eos_show_pim_ipv4_neighbor.textextract", "ee0c6f45667b584e0c7383450925360a5642cb9460f7f8bb09e5125f4ec8d535"),
		("arista_eos_show_port-channel_summary.textextract", "ac44bf7026e0b28a624865586e424ef76f508983e9fa2db5a151f2ecaa98ade8"),
		("arista_eos_show_processes_top_once.textextract", "924a8931afcb885d5c5cdf4844dfc0558e671853e9e8f5fedcbc4a51a3fa98ce"),
		("arista_eos_show_reload_cause.textextract", "8a28fdf350f5f233d84c71e5c37713c4b2a75293acea8a4c6ea65936da1b7e93"),
		("arista_eos_show_snmp_community.textextract", "08447787df0543f2313652a9ec53583880fffaf2160cda48505762b271312bed"),
		("arista_eos_show_version.textextract", "ea1850f35221a972dab1b10943b9311415778698e5bd0d185402c261d25740e1"),
		("arista_eos_show_vlan.textextract", "2b550677bcfc078cc41afb81caa84d86ffbdaa2a2ae7451d5c9b65822d5588cb"),
		("arista_eos_show_vrf.textextract", "c06cde3671bfc82466688c719111789f571d3e0f25cfec4b4a4e9154429378b9"),
	];

	private static (string Owner, TemplatePack Pack) AddedPackOf(RecordingTemplates scope) => Assert.Single(scope.AddedPacks);

	/// <summary>
	/// Verifies that the add verb adds one pack to the scope under the owner of this package, that the pack has the id and platform of the package and one variant in the format of TextExtract, and that the verb returns the scope.
	/// </summary>
	[Fact]
	public void AddAristaTemplates_OnAScope_AddsOnePackUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.AddAristaTemplates();

		// Assert
		(string owner, TemplatePack pack) = AddedPackOf(scope);
		Assert.Same(scope, returned);
		Assert.Equal(OWNER, owner);
		Assert.Equal(PACK_ID, pack.Id);
		Assert.Equal([PLATFORM], pack.Platforms);
		TemplateVariant variant = Assert.Single(pack.Variants);
		Assert.Equal("textextract", variant.Format);
		Assert.Equal(1, variant.FormatVersion);
		Assert.Equal([nameof(RecordingTemplates.AddPack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the pack is one object for every call, so adding it again is adding the same pack.
	/// </summary>
	[Fact]
	public void AddAristaTemplates_CalledTwice_AddsTheSamePackBothTimes()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		_ = scope.AddAristaTemplates().AddAristaTemplates();

		// Assert
		Assert.Equal(2, scope.AddedPacks.Count);
		Assert.Same(scope.AddedPacks[0].Pack, scope.AddedPacks[1].Pack);
	}

	/// <summary>
	/// Verifies the constants of the package with fixed literals: the id of the pack, with which the pack is added and with which it is removed again, the owner, the template platform, the id of the format and the prefix of the names of the embedded resources.
	/// </summary>
	[Fact]
	public void TheConstants_OfThePackage_AreTheFixedLiterals()
	{
		// Assert
		Assert.Equal("arista-templates", AristaTemplateExtensions.PACK_ID);
		Assert.Equal("GoldBull.NetTiller.Drivers.Arista", AristaTemplateExtensions.OWNER);
		Assert.Equal("arista_eos", AristaTemplateExtensions.PLATFORM);
		Assert.Equal("textextract", AristaTemplateExtensions.FORMAT);
		Assert.Equal("templates/", AristaTemplateExtensions.RESOURCE_PREFIX);
	}

	/// <summary>
	/// Verifies the join that makes the pack served only while the driver that reads it is registered: the platform of the pack is the one that the driver lists for its key, and the registry of a host that did not add the driver holds no driver for the key. The package has
	/// no template engine, so the pin that the engine serves the pack under that condition is in the tests of the umbrella package and of the template engine.
	/// </summary>
	[Fact]
	public void TheAristaPack_NamesThePlatformThatTheDriverListsAndNoDriverHoldsItWithoutTheVerb()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddAristaTemplates();
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddAristaDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		string[] platforms = [.. with.Resolve("arista_eos").GetTemplatePlatforms("arista_eos")];

		// Assert
		Assert.Equal(["arista_eos"], AddedPackOf(scope).Pack.Platforms);
		Assert.Equal(["arista_eos"], platforms);
		Assert.False(without.TryResolve("arista_eos", out DeviceDriver? absent));
		Assert.Null(absent);
	}

	/// <summary>
	/// Verifies what the source of the pack holds: the catalog, the licence and the version file of the collection, the platform file (not the attributes file of the folder, which is not embedded), and exactly the 47 templates named after the platform, each read through the
	/// embedded resources of this package.
	/// </summary>
	[Fact]
	public void TheAristaPack_Source_HoldsTheCatalogTheNoticeFilesAndFortySevenTemplates()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddAristaTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		string[] names = [.. source.Names];
		string[] templates = [.. names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Contains("index.textextract-catalog", names);
		Assert.Contains("LICENSE", names);
		Assert.Contains("NTC_TEMPLATES_VERSION", names);
		Assert.Contains("bundle-platforms.txt", names);
		Assert.DoesNotContain(".gitattributes", names);
		Assert.Equal(51, names.Length);
		Assert.Equal(47, templates.Length);
		Assert.Equal([.. _templates.Select(static template => template.Name)], templates);
		Assert.All(templates, static name => Assert.StartsWith("arista_eos_", name, StringComparison.Ordinal));
		using StreamReader version = new(source.Open("NTC_TEMPLATES_VERSION"), Encoding.UTF8);
		Assert.Equal("v9.3.0\n", version.ReadToEnd());
	}

	/// <summary>
	/// Verifies that the assembly of the package embeds exactly 51 resources, all of them under the folder of the templates: the 47 templates, the catalog, the licence, the version file and the platform file, and nothing else (the attributes file of the folder is not embedded), so no other file of the
	/// package is embedded by accident and no resource is lost.
	/// </summary>
	[Fact]
	public void TheAssembly_OfThePackage_EmbedsExactlyThe51ResourcesOfTheTemplateFolder()
	{
		// Act
		string[] resources = [.. typeof(AristaTemplateExtensions).Assembly.GetManifestResourceNames().Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(51, resources.Length);
		Assert.All(resources, static name => Assert.StartsWith("templates/", name, StringComparison.Ordinal));
		Assert.Equal(47, resources.Count(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)));
		Assert.Equal(
			["LICENSE", "NTC_TEMPLATES_VERSION", "bundle-platforms.txt", "index.textextract-catalog"],
			resources.Where(static name => !name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name["templates/".Length..]).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the platform file of the folder names the template platform of the pack and nothing else: the lines that are not comments or blank are exactly the one line, and the file ends with a line end.
	/// </summary>
	[Fact]
	public void TheAristaPack_PlatformFile_NamesTheTemplatePlatformOnly()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddAristaTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		using StreamReader file = new(source.Open("bundle-platforms.txt"), Encoding.UTF8);
		string text = file.ReadToEnd();
		string[] lines = [.. text.Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.Length > 0 && !line.StartsWith('#'))];

		// Assert
		Assert.Equal(["arista_eos"], lines);
		Assert.EndsWith("\n", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the embedded templates are byte for byte the templates that the shared bundle held before they moved: the SHA-256 of every one of the 47 files equals the digest that was recorded for it before the move.
	/// </summary>
	[Fact]
	public void TheAristaPack_Templates_AreByteIdenticalToTheTemplatesOfTheCollectionBeforeTheMove()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddAristaTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		(string Name, string Sha256)[] actual = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name => (name, DigestOf(source, name)))];

		// Assert
		Assert.Equal(_templates, actual);
	}

	/// <summary>
	/// Verifies that the catalog of the pack holds exactly 47 entries, each for the platform of the pack, and that the templates they name are exactly the 47 templates the pack holds: a template that no entry names, or an entry that names a template the pack lacks, is a defect
	/// of the package.
	/// </summary>
	[Fact]
	public void TheAristaPack_Catalog_ListsFortySevenEntriesThatNameTheTemplatesItHoldsForThePlatformOfThePack()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddAristaTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		string[] templates = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name[..^TEMPLATE_EXTENSION.Length]).Order(StringComparer.Ordinal)];

		// Act
		using StreamReader catalog = new(source.Open("index.textextract-catalog"), Encoding.UTF8);
		string[] rows = [.. catalog.ReadToEnd().Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.StartsWith("entry ", StringComparison.Ordinal))];
		string[] named = [.. rows.SelectMany(static row => row[(row.LastIndexOf(" uses ", StringComparison.Ordinal) + " uses ".Length)..].Split(',')).Select(static name => name.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(47, rows.Length);
		Assert.All(rows, static row => Assert.StartsWith("entry `arista_eos` `", row, StringComparison.Ordinal));
		Assert.Equal(47, named.Length);
		Assert.Equal(templates, named);
	}

	/// <summary>
	/// Verifies that the licence file of the folder is the licence of the collection that the templates were converted from, so the notice that the package ships has its source: the text names the Apache License.
	/// </summary>
	[Fact]
	public void TheAristaPack_Licence_IsTheApacheLicenceOfTheCollection()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddAristaTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		using StreamReader file = new(source.Open("LICENSE"), Encoding.UTF8);
		string text = file.ReadToEnd();

		// Assert
		Assert.Contains("Apache License", text, StringComparison.Ordinal);
		Assert.Contains("Version 2.0", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the verb that removes the pack removes the pack of the id of this package, under the owner of this package, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveAristaTemplates_OnAScope_RemovesThePackOfThePackageUnderItsOwner()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveAristaTemplates();

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PACK_ID)], scope.RemovedPacks);
		Assert.Equal([nameof(RecordingTemplates.RemovePack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template changes the template of the platform of this package under its owner, with the name and the content it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void UpdateAristaTemplate_OnAScope_UpdatesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.UpdateAristaTemplate("arista_eos_show_version", "textextract 1");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "arista_eos_show_version", "textextract 1")], scope.UpdatedTemplates);
		Assert.Equal([nameof(RecordingTemplates.UpdateTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes a template removes the template of the platform of this package under its owner, with the name it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveAristaTemplate_OnAScope_RemovesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveAristaTemplate("arista_eos_show_version");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "arista_eos_show_version")], scope.RemovedTemplates);
		Assert.Equal([nameof(RecordingTemplates.RemoveTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that every verb checks its arguments first, names them, and makes no call on the scope: a missing scope, a missing or blank name, and a missing content.
	/// </summary>
	[Fact]
	public void TheVerbs_WithAMissingScopeNameOrContent_ThrowAndNameTheArgumentBeforeAnyCall()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		string?[] scopeNames =
		[
			Assert.Throws<ArgumentNullException>(static () => AristaTemplateExtensions.AddAristaTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => AristaTemplateExtensions.RemoveAristaTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => AristaTemplateExtensions.UpdateAristaTemplate(null!, "name", "content")).ParamName,
			Assert.Throws<ArgumentNullException>(static () => AristaTemplateExtensions.RemoveAristaTemplate(null!, "name")).ParamName,
		];
		string?[] nameNames =
		[
			Assert.Throws<ArgumentNullException>(() => scope.UpdateAristaTemplate(null!, "content")).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope.RemoveAristaTemplate(null!)).ParamName,
			Assert.Throws<ArgumentException>(() => scope.UpdateAristaTemplate("  ", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => scope.RemoveAristaTemplate(string.Empty)).ParamName,
		];
		string? contentName = Assert.Throws<ArgumentNullException>(() => scope.UpdateAristaTemplate("name", null!)).ParamName;

		// Assert
		Assert.All(scopeNames, static name => Assert.Equal("templates", name));
		Assert.All(nameNames, static name => Assert.Equal("name", name));
		Assert.Equal("content", contentName);
		Assert.Empty(scope.Calls);
	}

	private static DeviceDriverRegistry RegistryOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}

	private static string DigestOf(ITemplateSource source, string name)
	{
		using Stream stream = source.Open(name);
		return Convert.ToHexStringLower(SHA256.HashData(stream));
	}

	// A templates scope that records every call, with its arguments, and changes nothing.
	private sealed class RecordingTemplates : ITemplatesBuilder
	{
		public List<string> Calls { get; } = [];

		public List<(string Owner, TemplatePack Pack)> AddedPacks { get; } = [];

		public List<(string Owner, string PackId)> RemovedPacks { get; } = [];

		public List<(string Owner, string Platform, string Name, string Content)> UpdatedTemplates { get; } = [];

		public List<(string Owner, string Platform, string Name)> RemovedTemplates { get; } = [];

		public IServiceCollection Services { get; } = new ServiceCollection();

		public string? Name => null;

		public IReadOnlyCollection<string> ReadableFormats => ["textextract"];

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
			UpdatedTemplates.Add((owner, platform, templateName, content));
			return this;
		}

		public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName)
		{
			Calls.Add(nameof(RemoveTemplate));
			RemovedTemplates.Add((owner, platform, templateName));
			return this;
		}
	}
}
