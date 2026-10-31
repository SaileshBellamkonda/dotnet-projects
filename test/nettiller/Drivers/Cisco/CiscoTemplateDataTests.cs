// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the data that the Cisco package ships for the templates scope: the four packs (ids, platforms, format, one shared source), the exact content of the folder of templates that the assembly embeds (the 332 templates, their catalog, the licence, the version file and the
/// platform file), the digests of the templates against what the shared bundle held before they moved, and the catalog of 326 entries.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests read the packs from a recording scope and open the source of their variant, which reads the resources of the assembly of the package. The catalog is read with the engine of the foundation package
/// (<c>TemplateCatalog</c>), which this test project references for that purpose. Every count, id, name and digest is a literal written out here, so a change of the folder is a deliberate change of a test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoTemplateDataTests
{
	private const string TEMPLATE_EXTENSION = ".textextract";

	// The four file-name prefixes of the templates, in the order IOS, IOS XR, NX-OS and ASA.
	private static readonly string[] _prefixes = ["cisco_ios_", "cisco_xr_", "cisco_nxos_", "cisco_asa_"];

	private static TemplatePack[] PacksOf()
	{
		CiscoTemplateRecordingScope scope = new();
		_ = scope.AddCiscoTemplates();
		return [.. scope.AddedPacks.Select(static added => added.Pack)];
	}

	private static ITemplateSource SourceOf() => PacksOf().Select(static pack => Assert.Single(pack.Variants).Source).First();

	private static string[] TemplateNamesOf(ITemplateSource source) => [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

	private static string TextOf(ITemplateSource source, string name)
	{
		using StreamReader reader = new(source.Open(name), Encoding.UTF8);
		return reader.ReadToEnd();
	}

	private static string DigestOf(ITemplateSource source, string name)
	{
		using Stream stream = source.Open(name);
		return Convert.ToHexStringLower(SHA256.HashData(stream));
	}

	/// <summary>
	/// Verifies the four packs that the verb adds with fixed literals: their ids and platforms in the order IOS, IOS XR, NX-OS and ASA, and that each has one variant in the format of TextExtract, version 1, over a source that reads embedded resources.
	/// </summary>
	[Fact]
	public void ThePacks_OfThePackage_HaveTheIdsPlatformsAndOneTextExtractVariantOfVersionOne()
	{
		// Act
		TemplatePack[] packs = PacksOf();

		// Assert
		Assert.Equal(["cisco-ios-templates", "cisco-xr-templates", "cisco-nxos-templates", "cisco-asa-templates"], packs.Select(static pack => pack.Id));
		Assert.Equal(["cisco_ios", "cisco_xr", "cisco_nxos", "cisco_asa"], packs.Select(static pack => string.Join(',', pack.Platforms)));
		Assert.All(
			packs,
			static pack =>
			{
				TemplateVariant variant = Assert.Single(pack.Variants);
				Assert.Equal("textextract", variant.Format);
				Assert.Equal(1, variant.FormatVersion);
				Assert.IsType<EmbeddedTemplateSource>(variant.Source);
			});
	}

	/// <summary>
	/// Verifies what the one shared source of the four packs holds: the catalog, the licence, the version file and the platform file of the collection, and exactly 332 templates, 143 of them named after
	/// IOS, 64 after IOS XR, 82 after NX-OS and 43 after the ASA, and none named after anything else.
	/// </summary>
	[Fact]
	public void TheSource_OfThePacks_HoldsTheCatalogTheNoticeFilesAndTheTemplatesOfTheFourPlatforms()
	{
		// Arrange
		ITemplateSource source = SourceOf();

		// Act
		string[] names = [.. source.Names];
		string[] templates = TemplateNamesOf(source);
		string[] others = [.. names.Where(static name => !name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
		int[] counts = [.. _prefixes.Select(prefix => templates.Count(name => name.StartsWith(prefix, StringComparison.Ordinal)))];

		// Assert
		Assert.Equal(336, names.Length);
		Assert.Equal(332, templates.Length);
		Assert.Equal(["LICENSE", "NTC_TEMPLATES_VERSION", "bundle-platforms.txt", "index.textextract-catalog"], others);
		Assert.Equal([143, 64, 82, 43], counts);
		Assert.All(templates, static name => Assert.Contains(_prefixes, prefix => name.StartsWith(prefix, StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the four packs read one and the same source object, so the folder is not read four times.
	/// </summary>
	[Fact]
	public void TheFourPacks_ReadOneSourceObject()
	{
		// Act
		ITemplateSource[] sources = [.. PacksOf().Select(static pack => Assert.Single(pack.Variants).Source)];

		// Assert
		Assert.Equal(4, sources.Length);
		Assert.All(sources, source => Assert.Same(sources[0], source));
	}

	/// <summary>
	/// Verifies that the assembly of the package embeds exactly 336 resources, all of them under the folder of the templates: the 332 templates, the catalog, the licence, the version file and the platform file, and nothing else (the attributes file of the folder is not embedded), so no other file of the
	/// package is embedded by accident and no resource is lost; and that the source of the packs lists exactly these resources, by the name below the folder.
	/// </summary>
	[Fact]
	public void TheAssembly_OfThePackage_EmbedsExactlyThe336ResourcesOfTheTemplateFolder()
	{
		// Act
		string[] resources = [.. typeof(CiscoTemplateExtensions).Assembly.GetManifestResourceNames().Order(StringComparer.Ordinal)];
		string[] listed = [.. SourceOf().Names.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(336, resources.Length);
		Assert.All(resources, static name => Assert.StartsWith("templates/", name, StringComparison.Ordinal));
		Assert.Equal(332, resources.Count(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)));
		Assert.Equal(
			["LICENSE", "NTC_TEMPLATES_VERSION", "bundle-platforms.txt", "index.textextract-catalog"],
			resources.Where(static name => !name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name["templates/".Length..]).Order(StringComparer.Ordinal));
		Assert.Equal([.. resources.Select(static name => name["templates/".Length..]).Order(StringComparer.Ordinal)], listed);
	}

	/// <summary>
	/// Verifies that the embedded templates are byte for byte the templates that the shared bundle held before they moved: the SHA-256 of every one of the 332 files equals the digest that was recorded for it before the move, and the names are the same 332.
	/// </summary>
	[Fact]
	public void TheTemplates_AreByteIdenticalToTheTemplatesOfTheSharedBundleBeforeTheMove()
	{
		// Arrange
		ITemplateSource source = SourceOf();

		// Act
		(string Name, string Sha256)[] actual = [.. TemplateNamesOf(source).Select(name => (name, DigestOf(source, name)))];

		// Assert
		Assert.Equal(332, CiscoTemplateDigests.Templates.Count);
		Assert.Equal(CiscoTemplateDigests.Templates, actual);
	}

	/// <summary>
	/// Verifies that the catalog is read without an error, that it holds exactly 326 entries, grouped by platform pattern as 139 for <c>cisco_ios</c>, 82 for <c>cisco_nxos</c>, 64 for <c>cisco_xr</c>, 39 for <c>cisco_asa</c> and two for <c>cisco_(asa|ftd)</c>, and
	/// that its file is the one that was converted (its SHA-256).
	/// </summary>
	[Fact]
	public void TheCatalog_ListsThe326EntriesOfTheFourPlatformsAndIsTheConvertedFile()
	{
		// Arrange
		ITemplateSource source = SourceOf();

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(TextOf(source, "index.textextract-catalog"));
		TemplateCatalog catalog = Assert.IsType<TemplateCatalog>(result.Catalog);
		(string Pattern, int Count)[] groups = [.. catalog.Entries.GroupBy(static entry => entry.PlatformPattern, StringComparer.Ordinal).OrderBy(static group => group.Key, StringComparer.Ordinal).Select(static group => (group.Key, group.Count()))];

		// Assert
		Assert.True(result.Succeeded);
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(326, catalog.Entries.Count);
		Assert.Equal([("cisco_(asa|ftd)", 2), ("cisco_asa", 39), ("cisco_ios", 139), ("cisco_nxos", 82), ("cisco_xr", 64)], groups);
		Assert.Equal("f30df1833cff6d5745b9a45ebf88a157ee15b7a773542d5659c98141cb0b1820", DigestOf(source, "index.textextract-catalog"));
	}

	/// <summary>
	/// Verifies that the templates the catalog names are exactly the 332 templates of the folder, so no template is unused and no entry names a template that the folder lacks, and that every entry names templates of its own platform only: the entries of <c>cisco_ios</c>
	/// name <c>cisco_ios_</c> templates, and so on, the entries of <c>cisco_(asa|ftd)</c> ASA templates.
	/// </summary>
	[Fact]
	public void TheCatalog_NamesExactlyTheTemplatesOfTheFolderAndEachEntryTheTemplatesOfItsOwnPlatform()
	{
		// Arrange
		ITemplateSource source = SourceOf();
		string[] templates = [.. TemplateNamesOf(source).Select(static name => name[..^TEMPLATE_EXTENSION.Length])];
		TemplateCatalog catalog = Assert.IsType<TemplateCatalog>(TemplateCatalog.Parse(TextOf(source, "index.textextract-catalog")).Catalog);

		// Act
		string[] named = [.. catalog.Entries.SelectMany(static entry => entry.TemplateNames).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] foreign = [.. catalog.Entries.Where(static entry => !entry.TemplateNames.All(name => name.StartsWith(PrefixOf(entry.PlatformPattern), StringComparison.Ordinal))).Select(static entry => entry.PlatformPattern + " " + entry.CommandPattern)];

		// Assert
		Assert.Equal(332, named.Length);
		Assert.Equal(templates, named);
		Assert.Empty(foreign);
	}

	/// <summary>
	/// Verifies, with fixed lookups on the catalog, which entry answers which platform and command: the ASA platform and the <c>cisco_ftd</c> platform that the shared entries serve, the commands <c>show version</c> of the four platforms, and the platforms <c>cisco_xe</c> and
	/// <c>cisco_ioswlc</c>, which have no entry because their device types fall back to <c>cisco_ios</c>.
	/// </summary>
	[Fact]
	public void TheCatalog_Find_AnswersThePlatformsOfThePacksAndNoneOfTheFallingBackOnes()
	{
		// Arrange
		TemplateCatalog catalog = Assert.IsType<TemplateCatalog>(TemplateCatalog.Parse(TextOf(SourceOf(), "index.textextract-catalog")).Catalog);

		// Act
		string?[] found =
		[
			TemplatesOf(catalog.Find("cisco_ios", "show version")),
			TemplatesOf(catalog.Find("cisco_xr", "show version")),
			TemplatesOf(catalog.Find("cisco_nxos", "show version")),
			TemplatesOf(catalog.Find("cisco_asa", "show version")),
			TemplatesOf(catalog.Find("cisco_ftd", "show arp")),
			TemplatesOf(catalog.Find("cisco_ftd", "ping")),
			TemplatesOf(catalog.Find("cisco_ftd", "show version")),
			TemplatesOf(catalog.Find("cisco_xe", "show version")),
			TemplatesOf(catalog.Find("cisco_ioswlc", "show ap summary")),
		];

		// Assert
		Assert.Equal("cisco_ios_show_version", found[0]);
		Assert.Equal("cisco_xr_show_version", found[1]);
		Assert.Equal("cisco_nxos_show_version", found[2]);
		Assert.Equal("cisco_asa_show_version", found[3]);
		Assert.Equal("cisco_asa_show_arp", found[4]);
		Assert.Equal("cisco_asa_ping", found[5]);
		Assert.Null(found[6]);
		Assert.Null(found[7]);
		Assert.Null(found[8]);
	}

	/// <summary>
	/// Verifies that the platform file of the folder names the four template platforms of the packs and records the two platforms that have no templates of their own: the lines that are not comments or blank are exactly the six lines, and the file ends with a line end.
	/// </summary>
	[Fact]
	public void ThePlatformFile_NamesTheFourTemplatePlatformsAndTheTwoFallingBackOnes()
	{
		// Arrange
		ITemplateSource source = SourceOf();

		// Act
		string text = TextOf(source, "bundle-platforms.txt");
		string[] lines = [.. text.Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.Length > 0 && !line.StartsWith('#'))];

		// Assert
		Assert.Equal(
			["cisco_asa", "cisco_ios", "cisco_nxos", "cisco_xr", "cisco_ioswlc no-templates   # falls back to cisco_ios", "cisco_xe no-templates   # falls back to cisco_ios"],
			lines);
		Assert.EndsWith("\n", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the notice files of the folder: the version of the collection that the templates were converted from and the licence of that collection.
	/// </summary>
	[Fact]
	public void TheNoticeFiles_NameTheCollectionAndItsLicence()
	{
		// Arrange
		ITemplateSource source = SourceOf();

		// Act
		string version = TextOf(source, "NTC_TEMPLATES_VERSION");
		string licence = TextOf(source, "LICENSE");

		// Assert
		Assert.Equal("v9.3.0\n", version);
		Assert.Contains("Apache License", licence, StringComparison.Ordinal);
		Assert.Contains("Version 2.0", licence, StringComparison.Ordinal);
		Assert.Contains("Jason Edelman", licence, StringComparison.Ordinal);
	}

	private static string? TemplatesOf(CatalogEntry? entry) => entry is null ? null : string.Join(',', entry.TemplateNames);

	private static string PrefixOf(string platformPattern) => platformPattern switch
	{
		"cisco_ios" => "cisco_ios_",
		"cisco_xr" => "cisco_xr_",
		"cisco_nxos" => "cisco_nxos_",
		"cisco_asa" or "cisco_(asa|ftd)" => "cisco_asa_",
		_ => throw new ArgumentOutOfRangeException(nameof(platformPattern), platformPattern, "Unknown platform pattern."),
	};
}
