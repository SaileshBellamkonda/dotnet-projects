// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// Tests of the verbs of the PaloAlto package on the templates scope: the pack that the add verb puts on the scope (its id, platform, format and the resources it reads), the content of those resources, and the calls that the other verbs make on the scope.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests call the verbs on a recording scope that implements <see cref="ITemplatesBuilder"/> and read the pack through the public surface of NetTiller.Core, the source of its variant.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PaloAltoTemplateVerbTests
{
	private const string OWNER = "GoldBull.NetTiller.Drivers.PaloAlto";

	private const string PLATFORM = "paloalto_panos";

	private const string PACK_ID = "paloalto-templates";

	private const string TEMPLATE_EXTENSION = ".textextract";

	// The digest of the 21 templates as they were in the shared bundle before they moved into this package: the SHA-256 of the text that holds, for every template in ordinal order of its file name, the name, a colon, the SHA-256 of the
	// file in lower-case hex and a line feed. A fixed literal, so a change of a template changes the digest and fails the test.
	private const string TEMPLATES_DIGEST = "214b9bfff3dcadf48eda0c92728af7438598224535e7cb4944e5cd6c4bfbeb72";

	private static (string Owner, TemplatePack Pack) AddedPackOf(RecordingTemplates scope) => Assert.Single(scope.AddedPacks);

	/// <summary>
	/// Verifies that the add verb adds one pack to the scope under the owner of this package, that the pack has the id and platform of the package and one variant in the format of TextExtract, and that the verb returns the scope.
	/// </summary>
	[Fact]
	public void AddPaloAltoTemplates_OnAScope_AddsOnePackUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.AddPaloAltoTemplates();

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
	public void AddPaloAltoTemplates_CalledTwice_AddsTheSamePackBothTimes()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		_ = scope.AddPaloAltoTemplates().AddPaloAltoTemplates();

		// Assert
		Assert.Equal(2, scope.AddedPacks.Count);
		Assert.Same(scope.AddedPacks[0].Pack, scope.AddedPacks[1].Pack);
	}

	/// <summary>
	/// Verifies that the id of the pack is the public constant of the package, the id with which the pack is added and with which it is removed again.
	/// </summary>
	[Fact]
	public void PackId_OfThePackage_IsPaloAltoTemplates()
	{
		// Assert
		Assert.Equal("paloalto-templates", PaloAltoTemplateExtensions.PACK_ID);
	}

	/// <summary>
	/// Verifies that the pack serves the platform that the driver of this package asks for, so the templates are reached for the device type of the driver: the platform of the pack is the template platform of the description and the one the driver lists.
	/// </summary>
	[Fact]
	public void ThePaloAltoPack_ServesTheTemplatePlatformOfTheDriver()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddPaloAltoTemplates();

		// Act
		string[] fromDriver = [.. new PaloAltoPanosDriver().GetTemplatePlatforms(PLATFORM)];

		// Assert
		Assert.Equal(["paloalto_panos"], AddedPackOf(scope).Pack.Platforms);
		Assert.Equal(["paloalto_panos"], fromDriver);
		Assert.Equal("paloalto_panos", PanOsPlatform.Descriptor.TemplatePlatform);
	}

	/// <summary>
	/// Verifies what the source of the pack holds: the catalog, the licence and the version file of the collection, and 21 templates named after the platform, each read through the embedded resources of this package.
	/// </summary>
	[Fact]
	public void ThePaloAltoPack_Source_HoldsTheCatalogTheNoticeFilesAndTwentyOneTemplates()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddPaloAltoTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		string[] names = [.. source.Names];
		string[] templates = [.. names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal))];

		// Assert
		Assert.Contains("index.textextract-catalog", names);
		Assert.Contains("LICENSE", names);
		Assert.Contains("NTC_TEMPLATES_VERSION", names);
		Assert.Contains("bundle-platforms.txt", names);
		Assert.DoesNotContain(".gitattributes", names);
		Assert.Equal(21, templates.Length);
		Assert.Contains("paloalto_panos_show_system_info.textextract", templates);
		Assert.Contains("paloalto_panos_show_routing_route.textextract", templates);
		Assert.All(templates, static name => Assert.StartsWith("paloalto_panos_", name, StringComparison.Ordinal));
		using StreamReader version = new(source.Open("NTC_TEMPLATES_VERSION"), Encoding.UTF8);
		Assert.Equal("v9.3.0\n", version.ReadToEnd());
	}

	/// <summary>
	/// Verifies that the platform file of the folder names the template platform of the driver and nothing else: the lines that are not comments or blank are the one platform of the pack.
	/// </summary>
	[Fact]
	public void ThePaloAltoPack_PlatformFile_NamesTheTemplatePlatformOfTheDriver()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddPaloAltoTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;

		// Act
		using StreamReader file = new(source.Open("bundle-platforms.txt"), Encoding.UTF8);
		string[] platforms = [.. file.ReadToEnd().Split('\n').Select(static line => line.Trim()).Where(static line => line.Length > 0 && !line.StartsWith('#'))];

		// Assert
		Assert.Equal(["paloalto_panos"], platforms);
	}

	/// <summary>
	/// Verifies that the embedded templates are byte for byte the templates that the shared bundle held before they moved: the digest over the name and the SHA-256 of every template equals the digest recorded before the move.
	/// </summary>
	[Fact]
	public void ThePaloAltoPack_Templates_AreByteIdenticalToTheTemplatesOfTheCollectionBeforeTheMove()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddPaloAltoTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		StringBuilder lines = new();

		// Act
		foreach (string name in source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
		{
			using Stream stream = source.Open(name);
			_ = lines.Append(name).Append(':').Append(Convert.ToHexStringLower(SHA256.HashData(stream))).Append('\n');
		}

		// Assert
		Assert.Equal(TEMPLATES_DIGEST, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lines.ToString()))));
	}

	/// <summary>
	/// Verifies that the catalog of the pack names exactly the 21 templates it holds, once the rows are read, each for the platform of the pack: a template that no row names, or a row that names a template the pack lacks, is a defect of the package.
	/// </summary>
	[Fact]
	public void ThePaloAltoPack_Catalog_NamesTheTemplatesItHoldsForThePlatformOfThePack()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddPaloAltoTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		string[] templates = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name[..^TEMPLATE_EXTENSION.Length]).Order(StringComparer.Ordinal)];

		// Act
		using StreamReader catalog = new(source.Open("index.textextract-catalog"), Encoding.UTF8);
		string[] rows = [.. catalog.ReadToEnd().Split('\n').Where(static line => line.StartsWith("entry ", StringComparison.Ordinal))];
		string[] named = [.. rows.Select(static row => row[(row.LastIndexOf(" uses ", StringComparison.Ordinal) + " uses ".Length)..].TrimEnd('\r')).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(21, rows.Length);
		Assert.All(rows, static row => Assert.StartsWith("entry `paloalto_panos` `", row, StringComparison.Ordinal));
		Assert.Equal(templates, named);
	}

	/// <summary>
	/// Verifies that the verb that removes the pack removes the pack of the id of this package, under the owner of this package, and returns the scope.
	/// </summary>
	[Fact]
	public void RemovePaloAltoTemplates_OnAScope_RemovesThePackOfThePackageUnderItsOwner()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemovePaloAltoTemplates();

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PACK_ID)], scope.RemovedPacks);
		Assert.Equal([nameof(RecordingTemplates.RemovePack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template changes the template of the platform of this package under its owner, with the name and the content it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void UpdatePaloAltoTemplate_OnAScope_UpdatesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.UpdatePaloAltoTemplate("paloalto_panos_show_system_info", "textextract 1");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "paloalto_panos_show_system_info", "textextract 1")], scope.UpdatedTemplates);
		Assert.Equal([nameof(RecordingTemplates.UpdateTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes a template removes the template of the platform of this package under its owner, with the name it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void RemovePaloAltoTemplate_OnAScope_RemovesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemovePaloAltoTemplate("paloalto_panos_show_system_info");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "paloalto_panos_show_system_info")], scope.RemovedTemplates);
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
			Assert.Throws<ArgumentNullException>(static () => PaloAltoTemplateExtensions.AddPaloAltoTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => PaloAltoTemplateExtensions.RemovePaloAltoTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => PaloAltoTemplateExtensions.UpdatePaloAltoTemplate(null!, "name", "content")).ParamName,
			Assert.Throws<ArgumentNullException>(static () => PaloAltoTemplateExtensions.RemovePaloAltoTemplate(null!, "name")).ParamName,
		];
		string?[] nameNames =
		[
			Assert.Throws<ArgumentNullException>(() => scope.UpdatePaloAltoTemplate(null!, "content")).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope.RemovePaloAltoTemplate(null!)).ParamName,
			Assert.Throws<ArgumentException>(() => scope.UpdatePaloAltoTemplate("  ", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => scope.RemovePaloAltoTemplate(string.Empty)).ParamName,
		];
		string? contentName = Assert.Throws<ArgumentNullException>(() => scope.UpdatePaloAltoTemplate("name", null!)).ParamName;

		// Assert
		Assert.All(scopeNames, static name => Assert.Equal("templates", name));
		Assert.All(nameNames, static name => Assert.Equal("name", name));
		Assert.Equal("content", contentName);
		Assert.Empty(scope.Calls);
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
