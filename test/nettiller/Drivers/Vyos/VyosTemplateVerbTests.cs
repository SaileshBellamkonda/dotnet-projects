// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Tests of the verbs of the Vyos package on the templates scope: the pack that the add verb puts on the scope (its id, the three platforms, format and the resources it reads), the content of those resources, the platforms that the driver reads it for, and the calls that the other
/// verbs make on the scope.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests call the verbs on a recording scope that implements <see cref="ITemplatesBuilder"/> and read the pack through the public surface of NetTiller.Core, the source of its variant. The pack holds the templates of the
/// three names of the platform (<c>vyos</c>, <c>vyatta_vyos</c> and <c>brocade_vyos</c>) in one variant. The pins that the template engine serves the pack for all three names only while the driver is registered, stops serving it for all three when the driver is removed, and
/// refuses the pack from a second owner, are in the tests of the umbrella package and of the template engine.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosTemplateVerbTests
{
	private const string OWNER = "GoldBull.NetTiller.Drivers.Vyos";

	private const string PLATFORM = "vyos";

	private const string PACK_ID = "vyos-templates";

	private const string TEMPLATE_EXTENSION = ".textextract";

	// The three templates as they were in the shared bundle before they moved into this package: the file name and the SHA-256 of the file in lower-case hex, in ordinal order of the file name. Fixed literals, so a change of a template changes its digest and fails the test.
	private static readonly (string Name, string Sha256)[] _templates =
	[
		("vyatta_vyos_show_arp.textextract", "b61172d309522e77b08489012bc2c506e18f00c6f9918f2ebce154a1f1416d9d"),
		("vyatta_vyos_show_interfaces.textextract", "ecdcecb5548a5ea44e7e2f1e6f862d37ac93936ad9ed42d284d3d7c8a4c7aa9e"),
		("vyatta_vyos_show_ip_bgp_summary.textextract", "218fcef1c95d4ef33e2fcf80e5ce3b34661710bad3114e12e5a7e6fb44124fdb"),
	];

	private static (string Owner, TemplatePack Pack) AddedPackOf(RecordingTemplates scope) => Assert.Single(scope.AddedPacks);

	/// <summary>
	/// Verifies that the add verb adds one pack to the scope under the owner of this package, that the pack has the id and the three platforms of the package and one variant in the format of TextExtract, and that the verb returns the scope.
	/// </summary>
	[Fact]
	public void AddVyosTemplates_OnAScope_AddsOnePackUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.AddVyosTemplates();

		// Assert
		(string owner, TemplatePack pack) = AddedPackOf(scope);
		Assert.Same(scope, returned);
		Assert.Equal(OWNER, owner);
		Assert.Equal(PACK_ID, pack.Id);
		Assert.Equal(["vyos", "vyatta_vyos", "brocade_vyos"], pack.Platforms);
		TemplateVariant variant = Assert.Single(pack.Variants);
		Assert.Equal("textextract", variant.Format);
		Assert.Equal(1, variant.FormatVersion);
		Assert.Equal([nameof(RecordingTemplates.AddPack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the pack is one object for every call, so adding it again is adding the same pack.
	/// </summary>
	[Fact]
	public void AddVyosTemplates_CalledTwice_AddsTheSamePackBothTimes()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		_ = scope.AddVyosTemplates().AddVyosTemplates();

		// Assert
		Assert.Equal(2, scope.AddedPacks.Count);
		Assert.Same(scope.AddedPacks[0].Pack, scope.AddedPacks[1].Pack);
	}

	/// <summary>
	/// Verifies the constants of the package with fixed literals: the id of the pack, with which the pack is added and with which it is removed again, the owner, the template platform that the verbs of one template name, the three platforms of the pack in order, the id of the
	/// format and the prefix of the names of the embedded resources.
	/// </summary>
	[Fact]
	public void TheConstants_OfThePackage_AreTheFixedLiterals()
	{
		// Assert
		Assert.Equal("vyos-templates", VyosTemplateExtensions.PACK_ID);
		Assert.Equal("GoldBull.NetTiller.Drivers.Vyos", VyosTemplateExtensions.OWNER);
		Assert.Equal("vyos", VyosTemplateExtensions.PLATFORM);
		Assert.Equal(["vyos", "vyatta_vyos", "brocade_vyos"], VyosTemplateExtensions.PLATFORMS);
		Assert.Equal("textextract", VyosTemplateExtensions.FORMAT);
		Assert.Equal("templates/", VyosTemplateExtensions.RESOURCE_PREFIX);
	}

	/// <summary>
	/// Verifies the join that makes the pack served only while the driver that reads it is registered, for all three names: the platforms of the pack are exactly the platforms that the driver lists for its three keys, and the registry of a host that did not add the driver holds
	/// no driver for any of the keys. The package has no template engine, so the pin that the engine serves the pack under that condition is in the tests of the umbrella package and of the template engine.
	/// </summary>
	[Fact]
	public void TheVyosPack_NamesThePlatformsThatTheDriverListsAndNoDriverHoldsThemWithoutTheVerb()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddVyosTemplates();
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddVyosDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		string[] listed = [.. ((string[])["vyos", "vyatta_vyos", "brocade_vyos"]).SelectMany(key => with.Resolve(key).GetTemplatePlatforms(key)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["brocade_vyos", "vyatta_vyos", "vyos"], AddedPackOf(scope).Pack.Platforms.Order(StringComparer.Ordinal));
		Assert.Equal(["brocade_vyos", "vyatta_vyos", "vyos"], listed);
		Assert.False(without.TryResolve("vyos", out DeviceDriver? absent));
		Assert.Null(absent);
		Assert.False(without.TryResolve("vyatta_vyos", out DeviceDriver? absentAlias));
		Assert.Null(absentAlias);
		Assert.False(without.TryResolve("brocade_vyos", out DeviceDriver? absentOtherAlias));
		Assert.Null(absentOtherAlias);
	}

	/// <summary>
	/// Verifies what the source of the pack holds: the catalog, the licence and the version file of the collection, the platform file (not the attributes file of the folder, which is not embedded), and exactly the three templates named after the platform, each read through
	/// the embedded resources of this package.
	/// </summary>
	[Fact]
	public void TheVyosPack_Source_HoldsTheCatalogTheNoticeFilesAndThreeTemplates()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddVyosTemplates();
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
		Assert.Equal(7, names.Length);
		Assert.Equal(3, templates.Length);
		Assert.Equal([.. _templates.Select(static template => template.Name)], templates);
		Assert.All(templates, static name => Assert.StartsWith("vyatta_vyos_", name, StringComparison.Ordinal));
		using StreamReader version = new(source.Open("NTC_TEMPLATES_VERSION"), Encoding.UTF8);
		Assert.Equal("v9.3.0\n", version.ReadToEnd());
	}

	/// <summary>
	/// Verifies that the assembly of the package embeds exactly seven resources, all of them under the folder of the templates: the three templates, the catalog, the licence, the version file and the platform file, and nothing else (the attributes file of the folder is not embedded), so no other file of the
	/// package is embedded by accident and no resource is lost.
	/// </summary>
	[Fact]
	public void TheAssembly_OfThePackage_EmbedsExactlyTheSevenResourcesOfTheTemplateFolder()
	{
		// Act
		string[] resources = [.. typeof(VyosTemplateExtensions).Assembly.GetManifestResourceNames().Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(7, resources.Length);
		Assert.All(resources, static name => Assert.StartsWith("templates/", name, StringComparison.Ordinal));
		Assert.Equal(3, resources.Count(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)));
		Assert.Equal(
			["LICENSE", "NTC_TEMPLATES_VERSION", "bundle-platforms.txt", "index.textextract-catalog"],
			resources.Where(static name => !name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name["templates/".Length..]).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the platform file of the folder names the three template platforms of the pack: the lines that are not comments or blank are exactly the three names in ordinal order, they are the platforms that the driver lists for its three keys, and the file ends with a line end.
	/// </summary>
	[Fact]
	public void TheVyosPack_PlatformFile_NamesTheThreeTemplatePlatformsOfTheDriver()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddVyosTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddVyosDriver());

		// Act
		using StreamReader file = new(source.Open("bundle-platforms.txt"), Encoding.UTF8);
		string text = file.ReadToEnd();
		string[] lines = [.. text.Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.Length > 0 && !line.StartsWith('#'))];
		string[] listed = [.. ((string[])["vyos", "vyatta_vyos", "brocade_vyos"]).SelectMany(key => registry.Resolve(key).GetTemplatePlatforms(key)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["brocade_vyos", "vyatta_vyos", "vyos"], lines);
		Assert.Equal(listed, lines);
		Assert.EndsWith("\n", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the embedded templates are byte for byte the templates that the shared bundle held before they moved: the SHA-256 of every one of the three files equals the digest that was recorded for it before the move.
	/// </summary>
	[Fact]
	public void TheVyosPack_Templates_AreByteIdenticalToTheTemplatesOfTheCollectionBeforeTheMove()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddVyosTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		(string Name, string Sha256)[] actual = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name => (name, DigestOf(source, name)))];

		// Assert
		Assert.Equal(_templates, actual);
	}

	/// <summary>
	/// Verifies that the catalog of the pack holds exactly three entries, each for the platforms that contain the word <c>vyos</c>, and that the templates they name are exactly the three templates the pack holds (each entry names one template): a template that no entry names,
	/// or an entry that names a template the pack lacks, is a defect of the package.
	/// </summary>
	[Fact]
	public void TheVyosPack_Catalog_ListsThreeEntriesThatNameTheTemplatesItHoldsForThePlatformsOfThePack()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddVyosTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		string[] templates = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name[..^TEMPLATE_EXTENSION.Length]).Order(StringComparer.Ordinal)];

		// Act
		using StreamReader catalog = new(source.Open("index.textextract-catalog"), Encoding.UTF8);
		string[] rows = [.. catalog.ReadToEnd().Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.StartsWith("entry ", StringComparison.Ordinal))];
		string[] named = [.. rows.SelectMany(static row => row[(row.LastIndexOf(" uses ", StringComparison.Ordinal) + " uses ".Length)..].Split(',')).Select(static name => name.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(3, rows.Length);
		Assert.All(rows, static row => Assert.StartsWith("entry `.*vyos.*` `", row, StringComparison.Ordinal));
		Assert.Equal(3, named.Length);
		Assert.Equal(templates, named);
	}

	/// <summary>
	/// Verifies, for each name, whether the platform pattern of the catalog entries takes it: the three names of the platform, the pack that is served for all of them, and never the name of another platform.
	/// </summary>
	/// <param name="name">The template platform.</param>
	/// <param name="isServed">Whether the pattern of the entries takes the name.</param>
	[Theory]
	[InlineData("vyos", true)]
	[InlineData("vyatta_vyos", true)]
	[InlineData("brocade_vyos", true)]
	[InlineData("linux", false)]
	[InlineData("frr", false)]
	[InlineData("acme_os", false)]
	[InlineData("vyatta", false)]
	public void TheVyosPack_CatalogPattern_TakesTheThreeNamesOfThePlatformOnly(string name, bool isServed)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		RecordingTemplates scope = new();
		_ = scope.AddVyosTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		using StreamReader catalog = new(source.Open("index.textextract-catalog"), Encoding.UTF8);
		string[] patterns = [.. catalog.ReadToEnd().Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.StartsWith("entry `", StringComparison.Ordinal)).Select(static row => row["entry `".Length..row.IndexOf('`', "entry `".Length)])];

		// Act
		bool matched = patterns.Distinct(StringComparer.Ordinal).Single() is { } pattern && Regex.IsMatch(name, "^(?:" + pattern + ")$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(isServed, matched);
	}

	/// <summary>
	/// Verifies that the licence file of the folder is the licence of the collection that the templates were converted from, so the notice that the package ships has its source: the text names the Apache License.
	/// </summary>
	[Fact]
	public void TheVyosPack_Licence_IsTheApacheLicenceOfTheCollection()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddVyosTemplates();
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
	public void RemoveVyosTemplates_OnAScope_RemovesThePackOfThePackageUnderItsOwner()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveVyosTemplates();

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PACK_ID)], scope.RemovedPacks);
		Assert.Equal([nameof(RecordingTemplates.RemovePack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template changes the template of the platform <c>vyos</c> under the owner of this package, with the name and the content it was given, and returns the scope: a change is by the name of the template, so one platform stands for the three names.
	/// </summary>
	[Fact]
	public void UpdateVyosTemplate_OnAScope_UpdatesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.UpdateVyosTemplate("vyatta_vyos_show_arp", "textextract 1");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "vyatta_vyos_show_arp", "textextract 1")], scope.UpdatedTemplates);
		Assert.Equal([nameof(RecordingTemplates.UpdateTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes a template removes the template of the platform <c>vyos</c> under the owner of this package, with the name it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveVyosTemplate_OnAScope_RemovesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveVyosTemplate("vyatta_vyos_show_arp");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "vyatta_vyos_show_arp")], scope.RemovedTemplates);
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
			Assert.Throws<ArgumentNullException>(static () => VyosTemplateExtensions.AddVyosTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => VyosTemplateExtensions.RemoveVyosTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => VyosTemplateExtensions.UpdateVyosTemplate(null!, "name", "content")).ParamName,
			Assert.Throws<ArgumentNullException>(static () => VyosTemplateExtensions.RemoveVyosTemplate(null!, "name")).ParamName,
		];
		string?[] nameNames =
		[
			Assert.Throws<ArgumentNullException>(() => scope.UpdateVyosTemplate(null!, "content")).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope.RemoveVyosTemplate(null!)).ParamName,
			Assert.Throws<ArgumentException>(() => scope.UpdateVyosTemplate("  ", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => scope.RemoveVyosTemplate(string.Empty)).ParamName,
		];
		string? contentName = Assert.Throws<ArgumentNullException>(() => scope.UpdateVyosTemplate("name", null!)).ParamName;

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
