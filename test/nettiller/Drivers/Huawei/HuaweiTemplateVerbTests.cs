// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of the verbs of the Huawei package on the templates scope: the pack that the add verb puts on the scope (its id, platform, format and the resources it reads), the content of those resources, the platforms that the two drivers read it for, and the calls that
/// the other verbs make on the scope.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests call the verbs on a recording scope that implements <see cref="ITemplatesBuilder"/> and read the pack through the public surface of NetTiller.Core, the source of its variant. The pack holds the templates of
/// the platform <c>huawei_vrp</c> only: the platform <c>huawei_vrpv8</c> has none of its own and falls back to them.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiTemplateVerbTests
{
	private const string OWNER = "GoldBull.NetTiller.Drivers.Huawei";

	private const string PLATFORM = "huawei_vrp";

	private const string PACK_ID = "huawei-templates";

	private const string TEMPLATE_EXTENSION = ".textextract";

	// The 38 templates as they were in the shared bundle before they moved into this package: the file name and the SHA-256 of the file in lower-case hex, in ordinal order of the file name. Fixed literals, so a change of a template changes its digest
	// and fails the test.
	private static readonly (string Name, string Sha256)[] _templates =
	[
		("huawei_vrp_dir.textextract", "a62ea66b9d2e99a218ce12d0ad2a3652faaf02444fb955cfd1657eeeb418e0fa"),
		("huawei_vrp_display_acl_all.textextract", "42bc64a02a862653c496564d2f1e4c73cca6e460c896fac4972a0cd99439114a"),
		("huawei_vrp_display_ap_all.textextract", "b396aaf506a54feaf09a7e0a67604449fd2b9c574bb31aa35e308d5505feb382"),
		("huawei_vrp_display_arp_all.textextract", "7ea35b7eeb9f129c65aff7027af4b0dc99ff21ef941bd53b79230066cd210462"),
		("huawei_vrp_display_arp_brief.textextract", "a5157394e58384c5d13deb3b7565afbdb0dc699eb7b9f9f140c30d6513a9a0eb"),
		("huawei_vrp_display_bgp_peer.textextract", "55b62248a48dc17ee46b44f418eedb2ba25d359972215e8dcc93b93d6d477608"),
		("huawei_vrp_display_device.textextract", "9ca9db97452e30f959a17ffe0935907b2f97a46e024069294d6d34b62a537833"),
		("huawei_vrp_display_eth-trunk.textextract", "a8acb21f3f4f61e27a76a4058cd5be5c701cb3ca99bac764283a540671b6adc9"),
		("huawei_vrp_display_http_server.textextract", "5430c8c7c62eee5aeaa04d4aac49fc8c0e256c09082911c3ff95d7cb08f61010"),
		("huawei_vrp_display_interface.textextract", "258fad211955ff099889852659d3b10ac3d8ab5f5dbfb2079dad18fce61a179c"),
		("huawei_vrp_display_interface_brief.textextract", "b0e4ba81f9f57a2dfcb7305b639f57d4c7874a66d1e5d0fb846de78af96f0768"),
		("huawei_vrp_display_interface_description.textextract", "3784260abfb34eb60c24397ec5665999b858bf08b9780ced09ed72e3ee93b1a1"),
		("huawei_vrp_display_ip_routing-table_verbose.textextract", "869db204ab5dfb8dec521c9b9d7b4fa13b9be60b439170079d5c1d4f559b25a9"),
		("huawei_vrp_display_ip_vpn-instance.textextract", "de063bbe28ed9b9f55854fd2f477dd5741090c3dfd7bc7ccfc55619be3f3d17a"),
		("huawei_vrp_display_ip_vpn-instance_interface.textextract", "32f7311d0c9eef44e23394f1d7b7778f89ac0917be86e0aa1739deed81092855"),
		("huawei_vrp_display_ipv6_neighbors.textextract", "5c000a72541221465743be4b1ee99156808632317624c7d56047584bc5c125d3"),
		("huawei_vrp_display_isis_peer.textextract", "fb0c97111e02fd876938e6237a746d02ffae194efb7623c57f80defe3af5042d"),
		("huawei_vrp_display_license_verbose.textextract", "a2fbea451be1177d6da5ca940fe8b25860d667759c35ee10b370a5a960ee5a99"),
		("huawei_vrp_display_lldp_neighbor.textextract", "3072b9d6b2388d36180754d3672c8aa691ec6e9ff5e7a4bd7641e869ed5fb1b6"),
		("huawei_vrp_display_mac-address.textextract", "1637a1094228af6e9557b78a65b84d2d3e5eca88cc6e8cb0c3e799f199e2e167"),
		("huawei_vrp_display_module-information_verbose.textextract", "d6d66cc724429a6acd738e36a888270acff5a32942b6f39349b1a80d37779673"),
		("huawei_vrp_display_mpls_te_tunnel.textextract", "86367485dd31f5f8c4f56daffb42b8fca161de267f1cde71d497ee5cc7cb3bcb"),
		("huawei_vrp_display_nat_server.textextract", "ec680a5eb39539d060111fbfe69043eb2ca1000cff816b37dd7da461e3fcaf73"),
		("huawei_vrp_display_ntp_status.textextract", "5abff3e4f46f1b086b27910bdffee08b7f37430ce621f1ceb47e321e27097ace"),
		("huawei_vrp_display_patch-information.textextract", "8f7f31abfc530676bca55cc84dd54ca61899fa8139e43291b657c7eeabbc157f"),
		("huawei_vrp_display_port_vlan.textextract", "e05e33ce91bd9835a2a16eb2f35bf5d82b4e0ace27c899dbc66d0db589741e58"),
		("huawei_vrp_display_service-set_all.textextract", "c68b381086036cf71b47c3cb458cc0ada7d303de6ddebaa164e744da9f884f50"),
		("huawei_vrp_display_service-set_id_id.textextract", "6bc84db4be0b77b66146e4d0ff85d8873a9ca6f917a6874f523eca6c7c6ba7a4"),
		("huawei_vrp_display_sn_license.textextract", "22b0a5ced6b467fea0179511a7d116c5110d6ac2f0c94ff7dea4e2a75252a2ac"),
		("huawei_vrp_display_snmp-agent_community_read.textextract", "638d1de08897ed7adf15b8d35298d1008c8620825c0b706359be70d5ae0ec41c"),
		("huawei_vrp_display_startup.textextract", "5d447b4817c95f1745aa4cb593fbe3ff085c433ebf42df85bcfd3386e3669187"),
		("huawei_vrp_display_telnet_server_status.textextract", "8e49af632ba2a4a9d59d8f79e71caec42301331ca84dd0e4a27672941dcefe24"),
		("huawei_vrp_display_temperature.textextract", "a3e41706a7e2342ba7b7f0db61c5b7720e07d452bb7c505ab279faf72fbc60a4"),
		("huawei_vrp_display_traffic-filter_applied-record.textextract", "417f2a01f06cea1e03f474784ec8b1405c2fecbe0c48b73c94142a4422e787e8"),
		("huawei_vrp_display_version.textextract", "5d73b78df1218611f1a156b062b3a0d43c94279c2b60ef73bc58d6346e51c876"),
		("huawei_vrp_display_vlan.textextract", "9315d1766e7095557ace7046e65eceffd058fefaf7638d7559af7e19ccf3e9b1"),
		("huawei_vrp_display_vlan_brief.textextract", "ded84a96ca3f120ace9d2b340a50eda1bc0c3b55438309f66aa5b3fa48fbd9a0"),
		("huawei_vrp_virtual-cable-test.textextract", "69d58b364390bef36d53c75e4110656e7d9af7d58d29ea267b3b681bbf2f3e58"),
	];

	private static (string Owner, TemplatePack Pack) AddedPackOf(RecordingTemplates scope) => Assert.Single(scope.AddedPacks);

	/// <summary>
	/// Verifies that the add verb adds one pack to the scope under the owner of this package, that the pack has the id and platform of the package and one variant in the format of TextExtract, and that the verb returns the scope.
	/// </summary>
	[Fact]
	public void AddHuaweiTemplates_OnAScope_AddsOnePackUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.AddHuaweiTemplates();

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
	public void AddHuaweiTemplates_CalledTwice_AddsTheSamePackBothTimes()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		_ = scope.AddHuaweiTemplates().AddHuaweiTemplates();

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
		Assert.Equal("huawei-templates", HuaweiTemplateExtensions.PACK_ID);
		Assert.Equal("GoldBull.NetTiller.Drivers.Huawei", HuaweiTemplateExtensions.OWNER);
		Assert.Equal("huawei_vrp", HuaweiTemplateExtensions.PLATFORM);
		Assert.Equal("textextract", HuaweiTemplateExtensions.FORMAT);
		Assert.Equal("templates/", HuaweiTemplateExtensions.RESOURCE_PREFIX);
	}

	/// <summary>
	/// Verifies the join that makes the pack served only while a driver that reads it is registered: the platform of the pack is the one that the driver of VRP lists for its keys, the driver of VRPv8 lists it as its fallback after its own, and the registry of a host that did
	/// not add a driver holds no driver for any of the keys. The package has no template engine, so the pin that the engine serves the pack under that condition is in the tests of the umbrella package and of the template engine.
	/// </summary>
	[Fact]
	public void TheHuaweiPack_NamesThePlatformThatTheDriversListAndNoDriverHoldsItWithoutTheVerb()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddHuaweiTemplates();
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddHuaweiDrivers());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		string[] vrp = [.. with.Resolve("huawei").GetTemplatePlatforms("huawei")];
		string[] alias = [.. with.Resolve("huawei_vrp").GetTemplatePlatforms("huawei_vrp")];
		string[] vrpv8 = [.. with.Resolve("huawei_vrpv8").GetTemplatePlatforms("huawei_vrpv8")];

		// Assert
		Assert.Equal(["huawei_vrp"], AddedPackOf(scope).Pack.Platforms);
		Assert.Equal(["huawei_vrp"], vrp);
		Assert.Equal(["huawei_vrp"], alias);
		Assert.Equal(["huawei_vrpv8", "huawei_vrp"], vrpv8);
		Assert.False(without.TryResolve("huawei", out DeviceDriver? absentVrp));
		Assert.False(without.TryResolve("huawei_vrp", out DeviceDriver? absentAlias));
		Assert.False(without.TryResolve("huawei_vrpv8", out DeviceDriver? absentVrpv8));
		Assert.Null(absentVrp);
		Assert.Null(absentAlias);
		Assert.Null(absentVrpv8);
	}

	/// <summary>
	/// Verifies what the source of the pack holds: the catalog, the licence and the version file of the collection, the platform file (not the attributes file of the folder, which is not embedded), and exactly the 38 templates named after the platform, each read
	/// through the embedded resources of this package.
	/// </summary>
	[Fact]
	public void TheHuaweiPack_Source_HoldsTheCatalogTheNoticeFilesAndThirtyEightTemplates()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddHuaweiTemplates();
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
		Assert.Equal(42, names.Length);
		Assert.Equal(38, templates.Length);
		Assert.Equal([.. _templates.Select(static template => template.Name)], templates);
		Assert.All(templates, static name => Assert.StartsWith("huawei_vrp_", name, StringComparison.Ordinal));
		using StreamReader version = new(source.Open("NTC_TEMPLATES_VERSION"), Encoding.UTF8);
		Assert.Equal("v9.3.0\n", version.ReadToEnd());
	}

	/// <summary>
	/// Verifies that the assembly of the package embeds exactly 42 resources, all of them under the folder of the templates: the 38 templates, the catalog, the licence, the version file and the platform file, and nothing else (the attributes file of the folder is not embedded), so no other file of the
	/// package is embedded by accident and no resource is lost.
	/// </summary>
	[Fact]
	public void TheAssembly_OfThePackage_EmbedsExactlyThe42ResourcesOfTheTemplateFolder()
	{
		// Act
		string[] resources = [.. typeof(HuaweiTemplateExtensions).Assembly.GetManifestResourceNames().Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(42, resources.Length);
		Assert.All(resources, static name => Assert.StartsWith("templates/", name, StringComparison.Ordinal));
		Assert.Equal(38, resources.Count(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)));
		Assert.Equal(
			["LICENSE", "NTC_TEMPLATES_VERSION", "bundle-platforms.txt", "index.textextract-catalog"],
			resources.Where(static name => !name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name["templates/".Length..]).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the platform file of the folder names the template platform of the pack and records the platform that has no templates of its own: the lines that are not comments or blank are exactly the two lines, and the file ends with a line end.
	/// </summary>
	[Fact]
	public void TheHuaweiPack_PlatformFile_NamesTheTemplatePlatformAndTheFallingBackPlatform()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddHuaweiTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		using StreamReader file = new(source.Open("bundle-platforms.txt"), Encoding.UTF8);
		string text = file.ReadToEnd();
		string[] lines = [.. text.Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.Length > 0 && !line.StartsWith('#'))];

		// Assert
		Assert.Equal(["huawei_vrp", "huawei_vrpv8 no-templates   # falls back to huawei_vrp"], lines);
		Assert.EndsWith("\n", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the embedded templates are byte for byte the templates that the shared bundle held before they moved: the SHA-256 of every one of the 38 files equals the digest that was recorded for it before the move.
	/// </summary>
	[Fact]
	public void TheHuaweiPack_Templates_AreByteIdenticalToTheTemplatesOfTheCollectionBeforeTheMove()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddHuaweiTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		(string Name, string Sha256)[] actual = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name => (name, DigestOf(source, name)))];

		// Assert
		Assert.Equal(_templates, actual);
	}

	/// <summary>
	/// Verifies that the catalog of the pack holds exactly 39 entries, each for the platform of the pack, and that the templates they name are exactly the 38 templates the pack holds (one entry names two templates): a template that no entry names, or an entry that names a
	/// template the pack lacks, is a defect of the package.
	/// </summary>
	[Fact]
	public void TheHuaweiPack_Catalog_ListsThirtyNineEntriesThatNameTheTemplatesItHoldsForThePlatformOfThePack()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddHuaweiTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		string[] templates = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name[..^TEMPLATE_EXTENSION.Length]).Order(StringComparer.Ordinal)];

		// Act
		using StreamReader catalog = new(source.Open("index.textextract-catalog"), Encoding.UTF8);
		string[] rows = [.. catalog.ReadToEnd().Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.StartsWith("entry ", StringComparison.Ordinal))];
		string[] named = [.. rows.SelectMany(static row => row[(row.LastIndexOf(" uses ", StringComparison.Ordinal) + " uses ".Length)..].Split(',')).Select(static name => name.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(39, rows.Length);
		Assert.All(rows, static row => Assert.StartsWith("entry `huawei_vrp` `", row, StringComparison.Ordinal));
		Assert.Equal(38, named.Length);
		Assert.Equal(templates, named);
	}

	/// <summary>
	/// Verifies that the licence file of the folder is the licence of the collection that the templates were converted from, so the notice that the package ships has its source: the text names the Apache License.
	/// </summary>
	[Fact]
	public void TheHuaweiPack_Licence_IsTheApacheLicenceOfTheCollection()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddHuaweiTemplates();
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
	public void RemoveHuaweiTemplates_OnAScope_RemovesThePackOfThePackageUnderItsOwner()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveHuaweiTemplates();

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PACK_ID)], scope.RemovedPacks);
		Assert.Equal([nameof(RecordingTemplates.RemovePack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template changes the template of the platform of this package under its owner, with the name and the content it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void UpdateHuaweiTemplate_OnAScope_UpdatesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.UpdateHuaweiTemplate("huawei_vrp_display_version", "textextract 1");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "huawei_vrp_display_version", "textextract 1")], scope.UpdatedTemplates);
		Assert.Equal([nameof(RecordingTemplates.UpdateTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes a template removes the template of the platform of this package under its owner, with the name it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveHuaweiTemplate_OnAScope_RemovesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveHuaweiTemplate("huawei_vrp_display_version");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "huawei_vrp_display_version")], scope.RemovedTemplates);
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
			Assert.Throws<ArgumentNullException>(static () => HuaweiTemplateExtensions.AddHuaweiTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiTemplateExtensions.RemoveHuaweiTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiTemplateExtensions.UpdateHuaweiTemplate(null!, "name", "content")).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiTemplateExtensions.RemoveHuaweiTemplate(null!, "name")).ParamName,
		];
		string?[] nameNames =
		[
			Assert.Throws<ArgumentNullException>(() => scope.UpdateHuaweiTemplate(null!, "content")).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope.RemoveHuaweiTemplate(null!)).ParamName,
			Assert.Throws<ArgumentException>(() => scope.UpdateHuaweiTemplate("  ", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => scope.RemoveHuaweiTemplate(string.Empty)).ParamName,
		];
		string? contentName = Assert.Throws<ArgumentNullException>(() => scope.UpdateHuaweiTemplate("name", null!)).ParamName;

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
