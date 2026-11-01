// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// Tests of the verbs of the MikroTik package on the templates scope: the pack that the add verb puts on the scope (its id, platform, format and the resources it reads), the content of those resources, and the calls that the other verbs make on the scope.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests call the verbs on a recording scope that implements <see cref="ITemplatesBuilder"/> and read the pack through the public surface of NetTiller.Core, the source of its variant.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikTemplateVerbTests
{
	private const string OWNER = "GoldBull.NetTiller.Drivers.MikroTik";

	private const string PLATFORM = "mikrotik_routeros";

	private const string PACK_ID = "mikrotik-templates";

	private const string TEMPLATE_EXTENSION = ".textextract";

	// The digest of the 47 templates as they were in the shared bundle before they moved into this package: the SHA-256 of the text that holds, for every template in ordinal order of its file name, the name, a colon, the SHA-256 of the
	// file in lower-case hex and a line feed. A fixed literal, so a change of a template changes the digest and fails the test.
	private const string TEMPLATES_DIGEST = "2cc4bed5c94783990efef6b283ea5293e53ad3469c9732f5813ca88425e46a65";

	private static (string Owner, TemplatePack Pack) AddedPackOf(RecordingTemplates scope) => Assert.Single(scope.AddedPacks);

	/// <summary>
	/// Verifies that the add verb adds one pack to the scope under the owner of this package, that the pack has the id and platform of the package and one variant in the format of TextExtract, and that the verb returns the scope.
	/// </summary>
	[Fact]
	public void AddMikroTikTemplates_OnAScope_AddsOnePackUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.AddMikroTikTemplates();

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
	public void AddMikroTikTemplates_CalledTwice_AddsTheSamePackBothTimes()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		_ = scope.AddMikroTikTemplates().AddMikroTikTemplates();

		// Assert
		Assert.Equal(2, scope.AddedPacks.Count);
		Assert.Same(scope.AddedPacks[0].Pack, scope.AddedPacks[1].Pack);
	}

	/// <summary>
	/// Verifies that the pack serves the platform that the driver of this package asks for, so the templates are reached for the device type of the driver: the platform of the pack is the template platform of the description and the one the driver lists.
	/// </summary>
	[Fact]
	public void TheMikroTikPack_ServesTheTemplatePlatformOfTheDriver()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddMikroTikTemplates();

		// Act
		string[] fromDriver = [.. new MikroTikDriver().GetTemplatePlatforms(PLATFORM)];

		// Assert
		Assert.Equal(["mikrotik_routeros"], AddedPackOf(scope).Pack.Platforms);
		Assert.Equal(["mikrotik_routeros"], fromDriver);
		Assert.Equal("mikrotik_routeros", MikroTikPlatform.Descriptor.TemplatePlatform);
	}

	/// <summary>
	/// Verifies what the source of the pack holds: the catalog, the licence and the version file of the collection, and 47 templates named after the platform, each read through the embedded resources of this package.
	/// </summary>
	[Fact]
	public void TheMikroTikPack_Source_HoldsTheCatalogTheNoticeFilesAndFortySevenTemplates()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddMikroTikTemplates();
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
		Assert.Equal(47, templates.Length);
		Assert.All(templates, static name => Assert.StartsWith("mikrotik_routeros_", name, StringComparison.Ordinal));
		using StreamReader version = new(source.Open("NTC_TEMPLATES_VERSION"), Encoding.UTF8);
		Assert.Equal("v9.3.0\n", version.ReadToEnd());
	}

	/// <summary>
	/// Verifies that the embedded templates are byte for byte the templates that the shared bundle held before they moved: the digest over the name and the SHA-256 of every template equals the digest recorded before the move.
	/// </summary>
	[Fact]
	public void TheMikroTikPack_Templates_AreByteIdenticalToTheTemplatesOfTheCollectionBeforeTheMove()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddMikroTikTemplates();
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
	/// Verifies that the catalog of the pack names exactly the 47 templates it holds, once the rows are read, each for the platform of the pack: a template that no row names, or a row that names a template the pack lacks, is a defect of the package.
	/// </summary>
	[Fact]
	public void TheMikroTikPack_Catalog_NamesTheTemplatesItHoldsForThePlatformOfThePack()
	{
		// Arrange
		RecordingTemplates scope = new();
		_ = scope.AddMikroTikTemplates();
		ITemplateSource source = Assert.Single(AddedPackOf(scope).Pack.Variants).Source;
		string[] templates = [.. source.Names.Where(static name => name.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)).Select(static name => name[..^TEMPLATE_EXTENSION.Length]).Order(StringComparer.Ordinal)];

		// Act
		using StreamReader catalog = new(source.Open("index.textextract-catalog"), Encoding.UTF8);
		string[] rows = [.. catalog.ReadToEnd().Split('\n').Where(static line => line.StartsWith("entry ", StringComparison.Ordinal))];
		string[] named = [.. rows.Select(static row => row[(row.LastIndexOf(" uses ", StringComparison.Ordinal) + " uses ".Length)..]).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(47, rows.Length);
		Assert.All(rows, static row => Assert.StartsWith("entry `mikrotik_routeros` `", row, StringComparison.Ordinal));
		Assert.Equal(templates, named);
	}

	/// <summary>
	/// Verifies that the verb that removes the pack removes the pack of the id of this package, under the owner of this package, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveMikroTikTemplates_OnAScope_RemovesThePackOfThePackageUnderItsOwner()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveMikroTikTemplates();

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PACK_ID)], scope.RemovedPacks);
		Assert.Equal([nameof(RecordingTemplates.RemovePack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template changes the template of the platform of this package under its owner, with the name and the content it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void UpdateMikroTikTemplate_OnAScope_UpdatesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.UpdateMikroTikTemplate("mikrotik_routeros_ip_address_print", "textextract 1");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "mikrotik_routeros_ip_address_print", "textextract 1")], scope.UpdatedTemplates);
		Assert.Equal([nameof(RecordingTemplates.UpdateTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes a template removes the template of the platform of this package under its owner, with the name it was given, and returns the scope.
	/// </summary>
	[Fact]
	public void RemoveMikroTikTemplate_OnAScope_RemovesTheTemplateOfThePlatformUnderTheOwnerOfThePackage()
	{
		// Arrange
		RecordingTemplates scope = new();

		// Act
		ITemplatesBuilder returned = scope.RemoveMikroTikTemplate("mikrotik_routeros_ip_address_print");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, PLATFORM, "mikrotik_routeros_ip_address_print")], scope.RemovedTemplates);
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
			Assert.Throws<ArgumentNullException>(static () => MikroTikTemplateExtensions.AddMikroTikTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => MikroTikTemplateExtensions.RemoveMikroTikTemplates(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => MikroTikTemplateExtensions.UpdateMikroTikTemplate(null!, "name", "content")).ParamName,
			Assert.Throws<ArgumentNullException>(static () => MikroTikTemplateExtensions.RemoveMikroTikTemplate(null!, "name")).ParamName,
		];
		string?[] nameNames =
		[
			Assert.Throws<ArgumentNullException>(() => scope.UpdateMikroTikTemplate(null!, "content")).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope.RemoveMikroTikTemplate(null!)).ParamName,
			Assert.Throws<ArgumentException>(() => scope.UpdateMikroTikTemplate("  ", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => scope.RemoveMikroTikTemplate(string.Empty)).ParamName,
		];
		string? contentName = Assert.Throws<ArgumentNullException>(() => scope.UpdateMikroTikTemplate("name", null!)).ParamName;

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
