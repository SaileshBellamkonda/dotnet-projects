// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// Tests of the verbs of the Juniper package on the templates scope: the pack that the add verb puts on the scope (its id, platform, format and the resources it reads), the content of those resources, and the calls that the other verbs make on the scope.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests call the verbs on a recording scope that implements <see cref="ITemplatesBuilder"/> and read the pack through the public surface of NetTiller.Core, the source of its variant.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JuniperTemplateVerbTests
{
	private const string OWNER = "GoldBull.NetTiller.Drivers.Juniper";

	private const string PLATFORM = "juniper_junos";

	private const string PACK_ID = "juniper-templates";

	private const string TEMPLATE_EXTENSION = ".textextract";

	// The 21 templates as they were in the shared bundle before they moved into this package: the file name and the SHA-256 of the file in lower-case hex, in ordinal order of the file name. Fixed literals, so a change of a template changes its digest
	// and fails the test.
	private static readonly (string Name, string Sha256)[] _templates =
	[
		("juniper_junos_show_arp_no-resolve.textextract", "6535ea3e9de0a5f2bc8049a59dd990720f6cb22da103a17dda8f9248fbff4b1b"),
		("juniper_junos_show_bgp_summary.textextract", "1229e27e62da08f80c4d707e4f7ef485feec5bb72d709943c827e769e9a260ea"),
		("juniper_junos_show_chassis_cluster_interfaces.textextract", "1837eba6478f646549947ed32f05ffb5e7aeb688da2ecba7c0c5629a8629ad0a"),
		("juniper_junos_show_chassis_cluster_status.textextract", "21e87665fe56831b7fd04fbab391307216ef4a7d56232ceab746db7f7baf78ae"),
		("juniper_junos_show_chassis_firmware.textextract", "0a6f83baaae501b862881c015eeb8a542e665cf23fb6151f4a9a1ade76c823bf"),
		("juniper_junos_show_chassis_hardware.textextract", "c057d97f645dfeb5c5f95937be0dd074713c585f3d8302e4bd05ea74ac0b7454"),
		("juniper_junos_show_ethernet-switching_interfaces.textextract", "c84f786afd47b7aa60146956bceffa92460cbce055f10bfef8711b214c4ea90e"),
		("juniper_junos_show_ethernet-switching_table.textextract", "dfc1a423b8b9246529942cab6aff40cde71aec106008bad037e9e84565090f28"),
		("juniper_junos_show_interfaces.textextract", "2ca26f19cac3c9aeb12b956ae0b3dc6acc09cd349f73f12d3b4cfce7e8cd1164"),
		("juniper_junos_show_isis_adjacency.textextract", "08b50d08b0f5a76d83c4a681c52b93d2076b190c546611f7685f5af428120741"),
		("juniper_junos_show_lacp_interfaces.textextract", "123b53af8765281cacf2039e75d74c776898eec942ae13e15f2fba4d570f9bf3"),
		("juniper_junos_show_lldp_neighbors.textextract", "78d0d67a57e82a801ff8f6df05d3296e5b27c0cc5df9ff1a67b0ee7ecff85f4b"),
		("juniper_junos_show_ospf_neighbor.textextract", "11b04b981a1afbe436fb3d51ec675133f631fcc7fc10027a8520e92ac11d9672"),
		("juniper_junos_show_route_summary.textextract", "793d11b43e33d9f930c1ceb2524e3141d969b70d9b7eae7613a95b4b1ac6746a"),
		("juniper_junos_show_rsvp_interface.textextract", "88d708b723e5debcc0a023631299475fc414cdfabbf4d3f187d806c238517205"),
		("juniper_junos_show_system_configuration_database_usage.textextract", "6316eca677c1537977175fd5b3b5bf5a8703a8f05a07a6e4cd15e65428054ff4"),
		("juniper_junos_show_system_processes_brief.textextract", "a3a58ab3656f74a305f83a7807666cedf94c957e0a03be78f62d368d5a64e9da"),
		("juniper_junos_show_system_processes_summary.textextract", "bcefe12d721654b8ed4c4c2433042854a3689a9bdcc73dc614c74a4e15d3098e"),
		("juniper_junos_show_system_uptime.textextract", "dbf159684b9bc01379d6948cc61bd1de3c8293efdf11caa4e7d9559e8d151183"),
		("juniper_junos_show_version.textextract", "e56b539dc18fb59303bef270ccbc7aa1d3b855917e75efc1efaaaf3ff4ebdd2f"),
		("juniper_junos_show_vlans.textextract", "0d18de0e959e15717f91ea7c5e28ad80a65c117cdf5cb9c694b76412631566d1"),
	];

	private static (string Owner, TemplatePack Pack) AddedPackOf(RecordingTemplates scope) => Assert.Single(scope.AddedPacks);

	/// <summary>
	/// Verifies that the add verb adds one pack to the scope under the owner of this package, that the pack has the id and platform of the package and one variant in the format of TextExtract, and that the verb returns the scope.
	/// </summary>
	[Fact]
	public void AddJuniperTemplates_OnAScope_AddsOnePackUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.AddJuniperTemplates();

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
	public void AddJuniperTemplates_CalledTwice_AddsTheSamePackBothTimes()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		_ = scope.AddJuniperTemplates().AddJuniperTemplates();

		// Assert
		Assert.Equal(2, scope.AddedPacks.Count);
		Assert.Same(scope.AddedPacks[0].Pack, scope.AddedPacks[1].Pack);
	}

	/// <summary>
	/// Verifies that the id of the pack is the public constant of the package, the id with which the pack is added and with which it is removed again.
	/// </summary>
	[Fact]
	public void PackId_OfThePackage_IsJuniperTemplates()
	{
		// Assert
		Assert.Equal("juniper-templates", JuniperTemplateExtensions.PACK_ID);
	}

	/// <summary>
	/// Verifies that the pack serves the platform that the driver of this package asks for, under both of its device types, so the templates are reached for the device type of the driver and for its alias: the platform of the pack is the template platform of the
	/// description and the one the driver lists.
	/// </summary>
	[Fact]
	public void TheJuniperPack_ServesTheTemplatePlatformOfTheDriver()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddJuniperTemplates();
		JuniperJunosDriver driver = new();

		// Act
		string[] fromDriver = [.. driver.GetTemplatePlatforms("juniper_junos")];
		string[] fromAlias = [.. driver.GetTemplatePlatforms("juniper")];

		// Assert
		Assert.Equal(["juniper_junos"], AddedPackOf(scope).Pack.Platforms);
		Assert.Equal(["juniper_junos"], fromDriver);
		Assert.Equal(["juniper_junos"], fromAlias);
		Assert.Equal("juniper_junos", JunosPlatform.Descriptor.TemplatePlatform);
	}

	/// <summary>
	/// Verifies what the source of the pack holds: the catalog, the licence and the version file of the collection, the platform file (not the attributes file of the folder, which is not embedded), and exactly the 21 templates named after the platform, each read
	/// through the embedded resources of this package.
	/// </summary>
	[Fact]
	public void TheJuniperPack_Source_HoldsTheCatalogTheNoticeFilesAndTwentyOneTemplates()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddJuniperTemplates();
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
		Assert.Equal(25, names.Length);
		Assert.Equal(21, templates.Length);
		Assert.Equal([.. _templates.Select(static template => template.Name)], templates);
		Assert.All(templates, static name => Assert.StartsWith("juniper_junos_", name, StringComparison.Ordinal));
		using StreamReader version = new(source.Open("NTC_TEMPLATES_VERSION"), Encoding.UTF8);
		Assert.Equal("v9.3.0\n", version.ReadToEnd());
	}

	/// <summary>
	/// Verifies that the platform file of the folder names the template platform of the driver and nothing else: the lines that are not comments or blank are the one platform of the pack.
	/// </summary>
	[Fact]
	public void TheJuniperPack_PlatformFile_NamesTheTemplatePlatformOfTheDriver()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddJuniperTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		using StreamReader file = new(source.Open("bundle-platforms.txt"), Encoding.UTF8);
		string[] platforms = [.. file.ReadToEnd().Split('\n').Select(static line => line.Trim()).Where(static line => line.Length > 0 && !line.StartsWith('#'))];

		// Assert
		Assert.Equal(["juniper_junos"], platforms);
	}

	/// <summary>
	/// Verifies that the embedded templates are byte for byte the templates that the shared bundle held before they moved: the SHA-256 of every one of the 21 files equals the digest that was recorded for it before the move.
	/// </summary>
	[Fact]
	public void TheJuniperPack_Templates_AreByteIdenticalToTheTemplatesOfTheCollectionBeforeTheMove()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddJuniperTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		(string Name, string Sha256)[] actual = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name => (name, DigestOf(source, name)))];

		// Assert
		Assert.Equal(_templates, actual);
	}

	/// <summary>
	/// Verifies that the catalog of the pack names exactly the 21 templates it holds, once the rows are read, each for the platform of the pack: a template that no row names, or a row that names a template the pack lacks, is a defect of the package.
	/// </summary>
	[Fact]
	public void TheJuniperPack_Catalog_NamesTheTemplatesItHoldsForThePlatformOfThePack()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddJuniperTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		string[] templates = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name[..^TEMPLATE_EXTENSION.Length]).Order(StringComparer.Ordinal)];

		// Act
		using StreamReader catalog = new(source.Open("index.textextract-catalog"), Encoding.UTF8);
		string[] rows = [.. catalog.ReadToEnd().Split('\n').Where(static line => line.StartsWith("entry ", StringComparison.Ordinal))];
		string[] named = [.. rows.Select(static row => row[(row.LastIndexOf(" uses ", StringComparison.Ordinal) + " uses ".Length)..].TrimEnd('\r')).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(21, rows.Length);
		Assert.All(rows, static row => Assert.StartsWith("entry `juniper_junos` `", row, StringComparison.Ordinal));
		Assert.Equal(templates, named);
	}

	/// <summary>
	/// Verifies that the verb that removes the pack removes the pack of the id of this package, under the owner of this package, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveJuniperTemplates_OnAScope_RemovesThePackOfThePackageUnderItsOwner()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveJuniperTemplates();

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PACK_ID)], scope.RemovedPacks);
		Assert.Equal([nameof(RecordingTemplates.RemovePack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template changes the template of the platform of this package under its owner, with the name and the content it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void UpdateJuniperTemplate_OnAScope_UpdatesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.UpdateJuniperTemplate("juniper_junos_show_version", "textextract 1");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "juniper_junos_show_version", "textextract 1")], scope.UpdatedTemplates);
		Assert.Equal([nameof(RecordingTemplates.UpdateTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes a template removes the template of the platform of this package under its owner, with the name it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveJuniperTemplate_OnAScope_RemovesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveJuniperTemplate("juniper_junos_show_version");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "juniper_junos_show_version")], scope.RemovedTemplates);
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
			Assert.Throws<ArgumentNullException>(static () => JuniperTemplateExtensions.AddJuniperTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => JuniperTemplateExtensions.RemoveJuniperTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => JuniperTemplateExtensions.UpdateJuniperTemplate(null!, "name", "content")).ParamName,
			Assert.Throws<ArgumentNullException>(static () => JuniperTemplateExtensions.RemoveJuniperTemplate(null!, "name")).ParamName,
		];
		string?[] nameNames =
		[
			Assert.Throws<ArgumentNullException>(() => scope.UpdateJuniperTemplate(null!, "content")).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope.RemoveJuniperTemplate(null!)).ParamName,
			Assert.Throws<ArgumentException>(() => scope.UpdateJuniperTemplate("  ", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => scope.RemoveJuniperTemplate(string.Empty)).ParamName,
		];
		string? contentName = Assert.Throws<ArgumentNullException>(() => scope.UpdateJuniperTemplate("name", null!)).ParamName;

		// Assert
		Assert.All(scopeNames, static name => Assert.Equal("templates", name));
		Assert.All(nameNames, static name => Assert.Equal("name", name));
		Assert.Equal("content", contentName);
		Assert.Empty(scope.Calls);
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
