// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of the verbs of the Linux package on the templates scope: the pack that the add verb puts on the scope (its id, platform, format and the resources it reads), the content of those resources, the platform that the driver reads it for, and the calls that
/// the other verbs make on the scope.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests call the verbs on a recording scope that implements <see cref="ITemplatesBuilder"/> and read the pack through the public surface of NetTiller.Core, the source of its variant. The pack holds the templates of
/// the platform <c>linux</c> only. The pins that the template engine serves the pack only while the driver is registered, and refuses it from a second owner, are in the tests of the umbrella package and of the template engine.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxTemplateVerbTests
{
	private const string OWNER = "GoldBull.NetTiller.Drivers.Linux";

	private const string PLATFORM = "linux";

	private const string PACK_ID = "linux-templates";

	private const string TEMPLATE_EXTENSION = ".textextract";

	// The 20 templates as they were in the shared bundle before they moved into this package: the file name and the SHA-256 of the file in lower-case hex, in ordinal order of the file name. Fixed literals, so a change of a template changes its digest
	// and fails the test.
	private static readonly (string Name, string Sha256)[] _templates =
	[
		("linux_arp_-a.textextract", "b3ea4f9d491adb8e5bf0303ad57dc3e8890262fc13aedd4e3f6462c14f52036a"),
		("linux_bluetoothctl_show.textextract", "27dcc4d172d5f0e369bb1ffe19d858520995aa8a7d96162ce6db521d549918c1"),
		("linux_dmidecode_-t_bios.textextract", "14dc892b0949226c8ae5fc2542317b386369212581731cb2db3033e14b1db975"),
		("linux_dmidecode_-t_memory.textextract", "e3c6daa541fd68487a2b0e1d4df6ea2109459cfdd80c7a79150a84d90e1ae76c"),
		("linux_dmidecode_-t_processor.textextract", "516cf6bfd96e9c13195ba9d94aeee8b70b62482b4e0ad5dec80bc53f861cbd28"),
		("linux_dmidecode_-t_system.textextract", "517e489f275bc48f885a6d3cccd16dc7efa200de7b12941650ca55bc2c70508c"),
		("linux_ip_address_show.textextract", "d24823467b92ae115e484e68c4cebc846bb631f94ee72201d1634ab3c78483c3"),
		("linux_ip_link_show.textextract", "a85ae05454a6b530cfe5d6962f68292d20001bbde06e39da3b81ef2bbb8ff4e9"),
		("linux_ip_route_show.textextract", "49b63992d1749d347be3d2c3724046ab0dbbbda2664f57a5ad3aa310109d5e58"),
		("linux_ip_vrf_show.textextract", "e01551282fb881f9ef6196a6662794b6818211bf20fbd2df33bfe082584b7523"),
		("linux_iwconfig.textextract", "e2c692d9ac3cb3ca57cd36410c50e97e3bdb068a01ca9632609cd5553d5cc80f"),
		("linux_iwlist_wlan0_scanning.textextract", "a1a2271ed1a4bbf3faf22b80ca0907c17fd35973e6ade36c3c8e819b92486aa9"),
		("linux_nmcli_connection_show.textextract", "b514553279e465de1396befe4ad37d30b85eaf502eca4afcd65f8206610405c2"),
		("linux_pct_config_1.textextract", "5d3173b14d864dec8a6a087e4705854d117450909cddeb0434fd82f7c9335648"),
		("linux_pct_list.textextract", "0dfdca1acb04d4c6f25e065728c55ac322bbead6e686801988ad3fab18c917ed"),
		("linux_pveversion.textextract", "52211a03e6f5da66e9c1b174e9da0412b6e0c9831ba192cca0e33bf7af2546b8"),
		("linux_qm_config_1.textextract", "2364f324228638dc45441386e01a4d4e457e09fa9b0c71acd6a2e79c029084d6"),
		("linux_qm_list.textextract", "687c745c28a909c9ffb0c1ce9da99feb50f6c1f8573321004d36e6fe80b2a426"),
		("linux_top.textextract", "adac6cbfe29569245d6e1da30058edb78b6b6b2b34a6b3233dc61f16a7584315"),
		("linux_vzlist.textextract", "14daf207327e19b47de7bd604cd12903d186bc019686e21d98f5fef376021f55"),
	];

	private static (string Owner, TemplatePack Pack) AddedPackOf(RecordingTemplates scope) => Assert.Single(scope.AddedPacks);

	/// <summary>
	/// Verifies that the add verb adds one pack to the scope under the owner of this package, that the pack has the id and platform of the package and one variant in the format of TextExtract, and that the verb returns the scope.
	/// </summary>
	[Fact]
	public void AddLinuxTemplates_OnAScope_AddsOnePackUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.AddLinuxTemplates();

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
	public void AddLinuxTemplates_CalledTwice_AddsTheSamePackBothTimes()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		_ = scope.AddLinuxTemplates().AddLinuxTemplates();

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
		Assert.Equal("linux-templates", LinuxTemplateExtensions.PACK_ID);
		Assert.Equal("GoldBull.NetTiller.Drivers.Linux", LinuxTemplateExtensions.OWNER);
		Assert.Equal("linux", LinuxTemplateExtensions.PLATFORM);
		Assert.Equal("textextract", LinuxTemplateExtensions.FORMAT);
		Assert.Equal("templates/", LinuxTemplateExtensions.RESOURCE_PREFIX);
	}

	/// <summary>
	/// Verifies the join that makes the pack served only while the driver that reads it is registered: the platform of the pack is the one that the driver lists for its key, and the registry of a host that did not add the driver holds no driver for the key. The package has no
	/// template engine, so the pin that the engine serves the pack under that condition is in the tests of the umbrella package and of the template engine.
	/// </summary>
	[Fact]
	public void TheLinuxPack_NamesThePlatformThatTheDriverListsAndNoDriverHoldsItWithoutTheVerb()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddLinuxTemplates();
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddLinuxDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		string[] linux = [.. with.Resolve("linux").GetTemplatePlatforms("linux")];

		// Assert
		Assert.Equal(["linux"], AddedPackOf(scope).Pack.Platforms);
		Assert.Equal(["linux"], linux);
		Assert.False(without.TryResolve("linux", out DeviceDriver? absent));
		Assert.Null(absent);
	}


	/// <summary>
	/// Verifies what the source of the pack holds: the catalog, the licence and the version file of the collection, the platform file (not the attributes file of the folder, which is not embedded), and exactly the 20 templates named after the platform, each read
	/// through the embedded resources of this package.
	/// </summary>
	[Fact]
	public void TheLinuxPack_Source_HoldsTheCatalogTheNoticeFilesAndTwentyTemplates()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddLinuxTemplates();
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
		Assert.All(templates, static name => Assert.StartsWith("linux_", name, StringComparison.Ordinal));
		using StreamReader version = new(source.Open("NTC_TEMPLATES_VERSION"), Encoding.UTF8);
		Assert.Equal("v9.3.0\n", version.ReadToEnd());
	}

	/// <summary>
	/// Verifies that the assembly of the package embeds exactly 24 resources, all of them under the folder of the templates: the 20 templates, the catalog, the licence, the version file and the platform file, and nothing else (the attributes file of the folder is not embedded), so no other file of the
	/// package is embedded by accident and no resource is lost.
	/// </summary>
	[Fact]
	public void TheAssembly_OfThePackage_EmbedsExactlyThe24ResourcesOfTheTemplateFolder()
	{
		// Act
		string[] resources = [.. typeof(LinuxTemplateExtensions).Assembly.GetManifestResourceNames().Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(24, resources.Length);
		Assert.All(resources, static name => Assert.StartsWith("templates/", name, StringComparison.Ordinal));
		Assert.Equal(20, resources.Count(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)));
		Assert.Equal(
			["LICENSE", "NTC_TEMPLATES_VERSION", "bundle-platforms.txt", "index.textextract-catalog"],
			resources.Where(static name => !name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name["templates/".Length..]).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the platform file of the folder names the template platform of the pack: the lines that are not comments or blank are exactly the one line, and the file ends with a line end.
	/// </summary>
	[Fact]
	public void TheLinuxPack_PlatformFile_NamesTheTemplatePlatformOfTheDriver()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddLinuxTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		using StreamReader file = new(source.Open("bundle-platforms.txt"), Encoding.UTF8);
		string text = file.ReadToEnd();
		string[] lines = [.. text.Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.Length > 0 && !line.StartsWith('#'))];

		// Assert
		Assert.Equal(["linux"], lines);
		Assert.EndsWith("\n", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the embedded templates are byte for byte the templates that the shared bundle held before they moved: the SHA-256 of every one of the 20 files equals the digest that was recorded for it before the move.
	/// </summary>
	[Fact]
	public void TheLinuxPack_Templates_AreByteIdenticalToTheTemplatesOfTheCollectionBeforeTheMove()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddLinuxTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		(string Name, string Sha256)[] actual = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name => (name, DigestOf(source, name)))];

		// Assert
		Assert.Equal(_templates, actual);
	}

	/// <summary>
	/// Verifies that the catalog of the pack holds exactly 20 entries, each for the platform of the pack, and that the templates they name are exactly the 20 templates the pack holds (each entry names one template): a template that no entry names, or an entry that names a
	/// template the pack lacks, is a defect of the package.
	/// </summary>
	[Fact]
	public void TheLinuxPack_Catalog_ListsTwentyEntriesThatNameTheTemplatesItHoldsForThePlatformOfThePack()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddLinuxTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		string[] templates = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name[..^TEMPLATE_EXTENSION.Length]).Order(StringComparer.Ordinal)];

		// Act
		using StreamReader catalog = new(source.Open("index.textextract-catalog"), Encoding.UTF8);
		string[] rows = [.. catalog.ReadToEnd().Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.StartsWith("entry ", StringComparison.Ordinal))];
		string[] named = [.. rows.SelectMany(static row => row[(row.LastIndexOf(" uses ", StringComparison.Ordinal) + " uses ".Length)..].Split(',')).Select(static name => name.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(20, rows.Length);
		Assert.All(rows, static row => Assert.StartsWith("entry `linux` `", row, StringComparison.Ordinal));
		Assert.Equal(20, named.Length);
		Assert.Equal(templates, named);
	}

	/// <summary>
	/// Verifies that the licence file of the folder is the licence of the collection that the templates were converted from, so the notice that the package ships has its source: the text names the Apache License.
	/// </summary>
	[Fact]
	public void TheLinuxPack_Licence_IsTheApacheLicenceOfTheCollection()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddLinuxTemplates();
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
	public void RemoveLinuxTemplates_OnAScope_RemovesThePackOfThePackageUnderItsOwner()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveLinuxTemplates();

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PACK_ID)], scope.RemovedPacks);
		Assert.Equal([nameof(RecordingTemplates.RemovePack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template changes the template of the platform of this package under its owner, with the name and the content it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void UpdateLinuxTemplate_OnAScope_UpdatesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.UpdateLinuxTemplate("linux_ip_link_show", "textextract 1");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "linux_ip_link_show", "textextract 1")], scope.UpdatedTemplates);
		Assert.Equal([nameof(RecordingTemplates.UpdateTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes a template removes the template of the platform of this package under its owner, with the name it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveLinuxTemplate_OnAScope_RemovesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveLinuxTemplate("linux_ip_link_show");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "linux_ip_link_show")], scope.RemovedTemplates);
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
			Assert.Throws<ArgumentNullException>(static () => LinuxTemplateExtensions.AddLinuxTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => LinuxTemplateExtensions.RemoveLinuxTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => LinuxTemplateExtensions.UpdateLinuxTemplate(null!, "name", "content")).ParamName,
			Assert.Throws<ArgumentNullException>(static () => LinuxTemplateExtensions.RemoveLinuxTemplate(null!, "name")).ParamName,
		];
		string?[] nameNames =
		[
			Assert.Throws<ArgumentNullException>(() => scope.UpdateLinuxTemplate(null!, "content")).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope.RemoveLinuxTemplate(null!)).ParamName,
			Assert.Throws<ArgumentException>(() => scope.UpdateLinuxTemplate("  ", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => scope.RemoveLinuxTemplate(string.Empty)).ParamName,
		];
		string? contentName = Assert.Throws<ArgumentNullException>(() => scope.UpdateLinuxTemplate("name", null!)).ParamName;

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
