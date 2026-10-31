// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of the verbs of the Fortinet package on the templates scope: the pack that the add verb puts on the scope (its id, platform, format and the resources it reads), the content of those resources, and the calls that the other verbs make on the scope.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests call the verbs on a recording scope that implements <see cref="ITemplatesBuilder"/> and read the pack through the public surface of NetTiller.Core, the source of its variant.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetTemplateVerbTests
{
	private const string OWNER = "GoldBull.NetTiller.Drivers.Fortinet";

	private const string PLATFORM = "fortinet";

	private const string PACK_ID = "fortinet-templates";

	private const string TEMPLATE_EXTENSION = ".textextract";

	// The 20 templates as they were in the shared bundle before they moved into this package: the file name and the SHA-256 of the file in lower-case hex, in ordinal order of the file name. Fixed literals, so a change of a template changes its digest
	// and fails the test.
	private static readonly (string Name, string Sha256)[] _templates =
	[
		("fortinet_diagnose_lldprx_port_neighbor_details_port-name.textextract", "ba9290b541f428083f9571d08c9e7f1d43e400b05c97a2347887e53146fa91cb"),
		("fortinet_diagnose_sys_top.textextract", "d1d9ac1f4936eb1b9d85c9e91104a387abb7aa24be389a31e852ce9b84bc8808"),
		("fortinet_execute_date.textextract", "5f5d8098cb879939793ff1bc000e7a001c79a84ce3379d94b3473e5dbdf4b068"),
		("fortinet_execute_dhcp_lease-list.textextract", "7511269a4c9c6632366847528e468871a796233b1667560d3c0296ddbace6e10"),
		("fortinet_execute_log_display.textextract", "b1104ca1d4c4f34200808a0fede32f54153be9788d9c117a7c7d9f1f23b0c84e"),
		("fortinet_execute_ping.textextract", "e78604a2b57e262fbd972c61465316f3e8c9c62d16511428536d5d6c171683b8"),
		("fortinet_execute_time.textextract", "e95e5ef483c390798b54f79996839da43e11230e3b32f0b30c34416df29acf25"),
		("fortinet_execute_traceroute.textextract", "1099156183751ea8e4e5bbea9f40731c61077ebc3c2e26d21869e558531cacb7"),
		("fortinet_fnsysctl_ifconfig.textextract", "d65bcc73846749a92c68d24d1e87295926406bf62608bf95c0c2f420ee964e9d"),
		("fortinet_get_hardware_nic.textextract", "b1a0a5ee3d7d22deb184104619b4e0f70c7492e2bca4f8df7cdc76a865eeaaf7"),
		("fortinet_get_hardware_nic_nic-name.textextract", "5a357c8eb04c66934f5a184cbb21211559d35ee60c33fca15bcaeac859d5867f"),
		("fortinet_get_router_info_bgp_neighbors.textextract", "fe850bf264b9b77beb7555a4ec36bf99e9ee188aae8668d94c35499f672be495"),
		("fortinet_get_router_info_bgp_summary.textextract", "7d8472a71c2ab956731e829a14df44799a7e8e8d2b393a17885f31266588e3fd"),
		("fortinet_get_router_info_ospf_status.textextract", "af13e98e27b3eaf71752109ab69f9a14955629a4f8a5a200f60db868792150c6"),
		("fortinet_get_router_info_routing-table_all.textextract", "3700c9ce93dbdddd796df701b702a46f850cfa20de6818b864125c30f45a319f"),
		("fortinet_get_system_arp.textextract", "cb728a73df05157bd88b68dfae8d6301754b5621c5bb30e7e97468c220a56f7c"),
		("fortinet_get_system_ha_status.textextract", "ded555cfa4584e80e5163a3694394e2b534e626eb4b600d613bff04162ee5e28"),
		("fortinet_get_system_interface.textextract", "eedd178139b0d71f5b0cbf63a584847637f372f59aebba885a29c3d48fc8b3e9"),
		("fortinet_get_system_interface_physical.textextract", "e8eb4adcc392c7e6efc42e102ba5b762c81b3172795ad13e4676036304a81b0c"),
		("fortinet_get_system_status.textextract", "91e0f4b12001ebcd8817b57ddcaf9e8c9a40a79f4be32445347c260037762770"),
	];

	private static (string Owner, TemplatePack Pack) AddedPackOf(RecordingTemplates scope) => Assert.Single(scope.AddedPacks);

	/// <summary>
	/// Verifies that the add verb adds one pack to the scope under the owner of this package, that the pack has the id and platform of the package and one variant in the format of TextExtract, and that the verb returns the scope.
	/// </summary>
	[Fact]
	public void AddFortinetTemplates_OnAScope_AddsOnePackUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.AddFortinetTemplates();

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
	public void AddFortinetTemplates_CalledTwice_AddsTheSamePackBothTimes()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		_ = scope.AddFortinetTemplates().AddFortinetTemplates();

		// Assert
		Assert.Equal(2, scope.AddedPacks.Count);
		Assert.Same(scope.AddedPacks[0].Pack, scope.AddedPacks[1].Pack);
	}

	/// <summary>
	/// Verifies that the id of the pack is the public constant of the package, the id with which the pack is added and with which it is removed again.
	/// </summary>
	[Fact]
	public void PackId_OfThePackage_IsFortinetTemplates()
	{
		// Assert
		Assert.Equal("fortinet-templates", FortinetTemplateExtensions.PACK_ID);
	}

	/// <summary>
	/// Verifies that the platform of the pack is the one the driver of this package lists for its device type, and that the registry of a host that did not add the driver holds no driver for it. That is the join that makes the pack served only while the driver is
	/// registered; the package has no template engine, so the pin that the engine serves the pack under that condition is in the tests of the umbrella package and of the template engine.
	/// </summary>
	[Fact]
	public void TheFortinetPack_NamesThePlatformThatTheDriverListsAndNoDriverHoldsItWithoutTheVerb()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddFortinetTemplates();
		FortinetDriver driver = new();
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddFortinetDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		string[] fromDriver = [.. driver.GetTemplatePlatforms("fortinet")];
		string[] fromRegistry = [.. with.Resolve("fortinet").GetTemplatePlatforms("fortinet")];
		bool resolvedWithout = without.TryResolve("fortinet", out DeviceDriver? absent);

		// Assert
		Assert.Equal(["fortinet"], AddedPackOf(scope).Pack.Platforms);
		Assert.Equal(["fortinet"], fromDriver);
		Assert.Equal(["fortinet"], fromRegistry);
		Assert.False(resolvedWithout);
		Assert.Null(absent);
	}

	/// <summary>
	/// Verifies what the source of the pack holds: the catalog, the licence and the version file of the collection, the platform file (not the attributes file of the folder, which is not embedded), and exactly the 20 templates named after the platform, each read
	/// through the embedded resources of this package.
	/// </summary>
	[Fact]
	public void TheFortinetPack_Source_HoldsTheCatalogTheNoticeFilesAndTwentyTemplates()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddFortinetTemplates();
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
		Assert.Equal(24, names.Length);
		Assert.Equal(20, templates.Length);
		Assert.Equal([.. _templates.Select(static template => template.Name)], templates);
		Assert.All(templates, static name => Assert.StartsWith("fortinet_", name, StringComparison.Ordinal));
		using StreamReader version = new(source.Open("NTC_TEMPLATES_VERSION"), Encoding.UTF8);
		Assert.Equal("v9.3.0\n", version.ReadToEnd());
	}

	/// <summary>
	/// Verifies that the platform file of the folder names the template platform of the driver and nothing else: the lines that are not comments or blank are the one platform of the pack.
	/// </summary>
	[Fact]
	public void TheFortinetPack_PlatformFile_NamesTheTemplatePlatformOfTheDriver()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddFortinetTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		using StreamReader file = new(source.Open("bundle-platforms.txt"), Encoding.UTF8);
		string[] platforms = [.. file.ReadToEnd().Split('\n').Select(static line => line.Trim()).Where(static line => line.Length > 0 && !line.StartsWith('#'))];

		// Assert
		Assert.Equal(["fortinet"], platforms);
	}

	/// <summary>
	/// Verifies that the embedded templates are byte for byte the templates that the shared bundle held before they moved: the SHA-256 of every one of the 20 files equals the digest that was recorded for it before the move.
	/// </summary>
	[Fact]
	public void TheFortinetPack_Templates_AreByteIdenticalToTheTemplatesOfTheCollectionBeforeTheMove()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddFortinetTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		(string Name, string Sha256)[] actual = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name => (name, DigestOf(source, name)))];

		// Assert
		Assert.Equal(_templates, actual);
	}

	/// <summary>
	/// Verifies that the catalog of the pack names exactly the 20 templates it holds, once the rows are read, each for the platform of the pack: a template that no row names, or a row that names a template the pack lacks, is a defect of the package.
	/// </summary>
	[Fact]
	public void TheFortinetPack_Catalog_NamesTheTemplatesItHoldsForThePlatformOfThePack()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddFortinetTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		string[] templates = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name[..^TEMPLATE_EXTENSION.Length]).Order(StringComparer.Ordinal)];

		// Act
		using StreamReader catalog = new(source.Open("index.textextract-catalog"), Encoding.UTF8);
		string[] rows = [.. catalog.ReadToEnd().Split('\n').Where(static line => line.StartsWith("entry ", StringComparison.Ordinal))];
		string[] named = [.. rows.Select(static row => row[(row.LastIndexOf(" uses ", StringComparison.Ordinal) + " uses ".Length)..].TrimEnd('\r')).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(20, rows.Length);
		Assert.All(rows, static row => Assert.StartsWith("entry `fortinet` `", row, StringComparison.Ordinal));
		Assert.Equal(templates, named);
	}

	/// <summary>
	/// Verifies that the verb that removes the pack removes the pack of the id of this package, under the owner of this package, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveFortinetTemplates_OnAScope_RemovesThePackOfThePackageUnderItsOwner()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveFortinetTemplates();

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PACK_ID)], scope.RemovedPacks);
		Assert.Equal([nameof(RecordingTemplates.RemovePack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template changes the template of the platform of this package under its owner, with the name and the content it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void UpdateFortinetTemplate_OnAScope_UpdatesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.UpdateFortinetTemplate("fortinet_get_system_status", "textextract 1");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "fortinet_get_system_status", "textextract 1")], scope.UpdatedTemplates);
		Assert.Equal([nameof(RecordingTemplates.UpdateTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes a template removes the template of the platform of this package under its owner, with the name it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveFortinetTemplate_OnAScope_RemovesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveFortinetTemplate("fortinet_get_system_status");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "fortinet_get_system_status")], scope.RemovedTemplates);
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
			Assert.Throws<ArgumentNullException>(static () => FortinetTemplateExtensions.AddFortinetTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => FortinetTemplateExtensions.RemoveFortinetTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => FortinetTemplateExtensions.UpdateFortinetTemplate(null!, "name", "content")).ParamName,
			Assert.Throws<ArgumentNullException>(static () => FortinetTemplateExtensions.RemoveFortinetTemplate(null!, "name")).ParamName,
		];
		string?[] nameNames =
		[
			Assert.Throws<ArgumentNullException>(() => scope.UpdateFortinetTemplate(null!, "content")).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope.RemoveFortinetTemplate(null!)).ParamName,
			Assert.Throws<ArgumentException>(() => scope.UpdateFortinetTemplate("  ", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => scope.RemoveFortinetTemplate(string.Empty)).ParamName,
		];
		string? contentName = Assert.Throws<ArgumentNullException>(() => scope.UpdateFortinetTemplate("name", null!)).ParamName;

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
