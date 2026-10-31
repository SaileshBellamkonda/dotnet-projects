// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the verbs of the Cisco package on the templates scope: the pack that each of the four add verbs puts on the scope (its id, platform, format and the resources it reads), the calls that the remove, update and remove-template verbs make on the scope, how the verbs
/// that handle the four packs together relate to the single verbs, and how every verb treats a missing scope, a missing or blank name and a missing content.
/// </summary>
/// <remarks>
/// <para>
/// The package has no reference to a template engine, so the tests call the verbs on a recording scope that implements <see cref="ITemplatesBuilder"/> and read the packs through the public surface of NetTiller.Core, the source of their variant. What the packs hold, byte for byte, is in
/// <see cref="CiscoTemplateDataTests"/>; what a template engine serves from them, and when, is in <see cref="CiscoTemplateReadTimeTests"/>. Every expected owner, pack id, platform, count and text is a literal written out here, so a change of one of them is a deliberate change of a test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoTemplateVerbTests
{
	private const string OWNER = "GoldBull.NetTiller.Drivers.Cisco";

	private const string IOS = "ios";

	private const string XR = "xr";

	private const string NXOS = "nxos";

	private const string ASA = "asa";

	private static (string Owner, TemplatePack Pack) AddedPackOf(CiscoTemplateRecordingScope scope) => Assert.Single(scope.AddedPacks);

	private static ITemplatesBuilder AddOne(ITemplatesBuilder scope, string key) => key switch
	{
		IOS => scope.AddCiscoIosTemplates(),
		XR => scope.AddCiscoXrTemplates(),
		NXOS => scope.AddCiscoNxosTemplates(),
		ASA => scope.AddCiscoAsaTemplates(),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ITemplatesBuilder RemoveOne(ITemplatesBuilder scope, string key) => key switch
	{
		IOS => scope.RemoveCiscoIosTemplates(),
		XR => scope.RemoveCiscoXrTemplates(),
		NXOS => scope.RemoveCiscoNxosTemplates(),
		ASA => scope.RemoveCiscoAsaTemplates(),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ITemplatesBuilder UpdateOne(ITemplatesBuilder scope, string key, string name, string content) => key switch
	{
		IOS => scope.UpdateCiscoIosTemplate(name, content),
		XR => scope.UpdateCiscoXrTemplate(name, content),
		NXOS => scope.UpdateCiscoNxosTemplate(name, content),
		ASA => scope.UpdateCiscoAsaTemplate(name, content),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ITemplatesBuilder RemoveTemplateOne(ITemplatesBuilder scope, string key, string name) => key switch
	{
		IOS => scope.RemoveCiscoIosTemplate(name),
		XR => scope.RemoveCiscoXrTemplate(name),
		NXOS => scope.RemoveCiscoNxosTemplate(name),
		ASA => scope.RemoveCiscoAsaTemplate(name),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	/// <summary>
	/// Verifies that the add verb of each platform adds one pack to the scope under the owner of this package, that the pack has the id and the one platform of its verb and one variant in the format of TextExtract, version 1, read from an embedded source, and that the verb
	/// returns the scope.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	/// <param name="packId">The id of the pack that the verb adds.</param>
	/// <param name="platform">The template platform of the pack.</param>
	[Theory]
	[InlineData(IOS, "cisco-ios-templates", "cisco_ios")]
	[InlineData(XR, "cisco-xr-templates", "cisco_xr")]
	[InlineData(NXOS, "cisco-nxos-templates", "cisco_nxos")]
	[InlineData(ASA, "cisco-asa-templates", "cisco_asa")]
	public void AddTheVerbOfOnePlatform_OnAScope_AddsOnePackUnderTheOwnerOfThePackage(string key, string packId, string platform)
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();

		// Act
		ITemplatesBuilder returned = AddOne(scope, key);

		// Assert
		(string owner, TemplatePack pack) = AddedPackOf(scope);
		Assert.Same(scope, returned);
		Assert.Equal(OWNER, owner);
		Assert.Equal(packId, pack.Id);
		Assert.Equal([platform], pack.Platforms);
		TemplateVariant variant = Assert.Single(pack.Variants);
		Assert.Equal("textextract", variant.Format);
		Assert.Equal(1, variant.FormatVersion);
		Assert.IsType<EmbeddedTemplateSource>(variant.Source);
		Assert.Equal([nameof(CiscoTemplateRecordingScope.AddPack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the pack of each platform is one object for every call, so adding it again is adding the same pack.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	[Theory]
	[InlineData(IOS)]
	[InlineData(XR)]
	[InlineData(NXOS)]
	[InlineData(ASA)]
	public void AddTheVerbOfOnePlatform_CalledTwice_AddsTheSamePackBothTimes(string key)
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();

		// Act
		_ = AddOne(AddOne(scope, key), key);

		// Assert
		Assert.Equal(2, scope.AddedPacks.Count);
		Assert.Same(scope.AddedPacks[0].Pack, scope.AddedPacks[1].Pack);
	}

	/// <summary>
	/// Verifies that the four packs are four different objects with four different ids, and that their variants read one and the same source: the folder of the templates holds the four platforms, and each pack serves its own platform only.
	/// </summary>
	[Fact]
	public void TheFourPacks_AreFourObjectsThatReadOneSharedSource()
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();
		_ = scope.AddCiscoIosTemplates().AddCiscoXrTemplates().AddCiscoNxosTemplates().AddCiscoAsaTemplates();

		// Act
		TemplatePack[] packs = [.. scope.AddedPacks.Select(static added => added.Pack)];
		ITemplateSource[] sources = [.. packs.Select(static pack => Assert.Single(pack.Variants).Source)];

		// Assert
		Assert.Equal(4, packs.Distinct(ReferenceEqualityComparer.Instance).Count());
		Assert.Equal(["cisco-ios-templates", "cisco-xr-templates", "cisco-nxos-templates", "cisco-asa-templates"], packs.Select(static pack => pack.Id));
		Assert.Equal(4, sources.Length);
		Assert.All(sources, source => Assert.Same(sources[0], source));
	}

	/// <summary>
	/// Verifies the constants of the package with fixed literals: the id of each pack, with which the pack is added and with which it is removed again, the owner, the template platform of each pack, the id of the format and the prefix of the names of the embedded resources.
	/// </summary>
	[Fact]
	public void TheConstants_OfThePackage_AreTheFixedLiterals()
	{
		// Assert
		Assert.Equal("cisco-ios-templates", CiscoTemplateExtensions.IOS_PACK_ID);
		Assert.Equal("cisco-xr-templates", CiscoTemplateExtensions.XR_PACK_ID);
		Assert.Equal("cisco-nxos-templates", CiscoTemplateExtensions.NXOS_PACK_ID);
		Assert.Equal("cisco-asa-templates", CiscoTemplateExtensions.ASA_PACK_ID);
		Assert.Equal("GoldBull.NetTiller.Drivers.Cisco", CiscoTemplateExtensions.OWNER);
		Assert.Equal("cisco_ios", CiscoTemplateExtensions.IOS_PLATFORM);
		Assert.Equal("cisco_xr", CiscoTemplateExtensions.XR_PLATFORM);
		Assert.Equal("cisco_nxos", CiscoTemplateExtensions.NXOS_PLATFORM);
		Assert.Equal("cisco_asa", CiscoTemplateExtensions.ASA_PLATFORM);
		Assert.Equal("textextract", CiscoTemplateExtensions.FORMAT);
		Assert.Equal("templates/", CiscoTemplateExtensions.RESOURCE_PREFIX);
	}

	/// <summary>
	/// Verifies that the verb that adds the four packs adds them in the order IOS, IOS XR, NX-OS and ASA, under the owner of this package, that they are the packs of the four single verbs (the same objects, so the group is nothing but the four verbs), and that it returns the scope.
	/// </summary>
	[Fact]
	public void AddCiscoTemplates_OnAScope_AddsTheFourPacksOfTheSingleVerbsInTheOrderIosXrNxosAsa()
	{
		// Arrange
		CiscoTemplateRecordingScope group = new();
		CiscoTemplateRecordingScope singles = new();

		// Act
		ITemplatesBuilder returned = group.AddCiscoTemplates();
		_ = singles.AddCiscoIosTemplates().AddCiscoXrTemplates().AddCiscoNxosTemplates().AddCiscoAsaTemplates();

		// Assert
		Assert.Same(group, returned);
		Assert.Equal(
			[(OWNER, "cisco-ios-templates"), (OWNER, "cisco-xr-templates"), (OWNER, "cisco-nxos-templates"), (OWNER, "cisco-asa-templates")],
			group.AddedPacks.Select(static added => (added.Owner, added.Pack.Id)));
		Assert.Equal(
			[nameof(CiscoTemplateRecordingScope.AddPack), nameof(CiscoTemplateRecordingScope.AddPack), nameof(CiscoTemplateRecordingScope.AddPack), nameof(CiscoTemplateRecordingScope.AddPack)],
			group.Calls);
		Assert.Equal(4, singles.AddedPacks.Count);
		Assert.All(group.AddedPacks.Zip(singles.AddedPacks), static pair => Assert.Same(pair.Second.Pack, pair.First.Pack));
	}

	/// <summary>
	/// Verifies that the verb that adds the four packs, called twice, adds the same four packs twice, so that the second call changes nothing in an engine that replaces a pack of the same id with the same pack.
	/// </summary>
	[Fact]
	public void AddCiscoTemplates_CalledTwice_AddsTheSameFourPacksBothTimes()
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();

		// Act
		_ = scope.AddCiscoTemplates().AddCiscoTemplates();

		// Assert
		Assert.Equal(8, scope.AddedPacks.Count);
		Assert.All(Enumerable.Range(0, 4), index => Assert.Same(scope.AddedPacks[index].Pack, scope.AddedPacks[index + 4].Pack));
	}

	/// <summary>
	/// Verifies that the remove verb of each platform removes the pack of its id under the owner of this package, makes no other call, and returns the scope.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	/// <param name="packId">The id of the pack that the verb removes.</param>
	[Theory]
	[InlineData(IOS, "cisco-ios-templates")]
	[InlineData(XR, "cisco-xr-templates")]
	[InlineData(NXOS, "cisco-nxos-templates")]
	[InlineData(ASA, "cisco-asa-templates")]
	public void RemoveTheVerbOfOnePlatform_OnAScope_RemovesThePackOfThePlatformUnderItsOwner(string key, string packId)
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();

		// Act
		ITemplatesBuilder returned = RemoveOne(scope, key);

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, packId)], scope.RemovedPacks);
		Assert.Equal([nameof(CiscoTemplateRecordingScope.RemovePack)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes the four packs removes the packs of the ids IOS, IOS XR, NX-OS and ASA, in that order, under the owner of this package, makes no other call, and returns the scope: the same calls as the four single verbs.
	/// </summary>
	[Fact]
	public void RemoveCiscoTemplates_OnAScope_RemovesTheFourPacksInTheOrderIosXrNxosAsa()
	{
		// Arrange
		CiscoTemplateRecordingScope group = new();
		CiscoTemplateRecordingScope singles = new();

		// Act
		ITemplatesBuilder returned = group.RemoveCiscoTemplates();
		_ = singles.RemoveCiscoIosTemplates().RemoveCiscoXrTemplates().RemoveCiscoNxosTemplates().RemoveCiscoAsaTemplates();

		// Assert
		Assert.Same(group, returned);
		Assert.Equal([(OWNER, "cisco-ios-templates"), (OWNER, "cisco-xr-templates"), (OWNER, "cisco-nxos-templates"), (OWNER, "cisco-asa-templates")], group.RemovedPacks);
		Assert.Equal(singles.RemovedPacks, group.RemovedPacks);
		Assert.Equal(
			[nameof(CiscoTemplateRecordingScope.RemovePack), nameof(CiscoTemplateRecordingScope.RemovePack), nameof(CiscoTemplateRecordingScope.RemovePack), nameof(CiscoTemplateRecordingScope.RemovePack)],
			group.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template changes the template of the platform of its verb under the owner of this package, with the name and the content it was given, makes no other call, and returns the scope.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	/// <param name="platform">The template platform that the verb names.</param>
	[Theory]
	[InlineData(IOS, "cisco_ios")]
	[InlineData(XR, "cisco_xr")]
	[InlineData(NXOS, "cisco_nxos")]
	[InlineData(ASA, "cisco_asa")]
	public void UpdateTheTemplateVerbOfOnePlatform_OnAScope_UpdatesTheTemplateOfThePlatformUnderTheOwnerOfThePackage(string key, string platform)
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();

		// Act
		ITemplatesBuilder returned = UpdateOne(scope, key, "cisco_template_show_version", "textextract 1");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, platform, "cisco_template_show_version", "textextract 1")], scope.UpdatedTemplates);
		Assert.Equal([nameof(CiscoTemplateRecordingScope.UpdateTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that removes a template removes the template of the platform of its verb under the owner of this package, with the name it was given, makes no other call, and returns the scope.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	/// <param name="platform">The template platform that the verb names.</param>
	[Theory]
	[InlineData(IOS, "cisco_ios")]
	[InlineData(XR, "cisco_xr")]
	[InlineData(NXOS, "cisco_nxos")]
	[InlineData(ASA, "cisco_asa")]
	public void RemoveTheTemplateVerbOfOnePlatform_OnAScope_RemovesTheTemplateOfThePlatformUnderTheOwnerOfThePackage(string key, string platform)
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();

		// Act
		ITemplatesBuilder returned = RemoveTemplateOne(scope, key, "cisco_template_show_version");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal([(OWNER, platform, "cisco_template_show_version")], scope.RemovedTemplates);
		Assert.Equal([nameof(CiscoTemplateRecordingScope.RemoveTemplate)], scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template hands an empty content to the scope as it is: only a missing content is refused, so a template can be replaced by an empty text and the engine decides what that means.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	[Theory]
	[InlineData(IOS)]
	[InlineData(XR)]
	[InlineData(NXOS)]
	[InlineData(ASA)]
	public void UpdateTheTemplateVerbOfOnePlatform_WithAnEmptyContent_HandsTheEmptyContentToTheScope(string key)
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();

		// Act
		_ = UpdateOne(scope, key, "cisco_template_show_version", string.Empty);

		// Assert
		Assert.Equal(string.Empty, Assert.Single(scope.UpdatedTemplates).Content);
	}

	/// <summary>
	/// Verifies that the verbs that add and remove packs check their scope first and name it, for the four platforms: the verbs of a platform and the verbs that handle the four packs together.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	[Theory]
	[InlineData(IOS)]
	[InlineData(XR)]
	[InlineData(NXOS)]
	[InlineData(ASA)]
	public void ThePackVerbsOfOnePlatform_WithAMissingScope_ThrowAndNameTheScopeArgument(string key)
	{
		// Act
		string? add = Assert.Throws<ArgumentNullException>(() => AddOne(null!, key)).ParamName;
		string? remove = Assert.Throws<ArgumentNullException>(() => RemoveOne(null!, key)).ParamName;

		// Assert
		Assert.Equal("templates", add);
		Assert.Equal("templates", remove);
	}

	/// <summary>
	/// Verifies that the verbs that add and remove the four packs together check their scope and name it.
	/// </summary>
	[Fact]
	public void TheGroupVerbs_WithAMissingScope_ThrowAndNameTheScopeArgument()
	{
		// Act
		string? add = Assert.Throws<ArgumentNullException>(static () => CiscoTemplateExtensions.AddCiscoTemplates(null!)).ParamName;
		string? remove = Assert.Throws<ArgumentNullException>(static () => CiscoTemplateExtensions.RemoveCiscoTemplates(null!)).ParamName;

		// Assert
		Assert.Equal("templates", add);
		Assert.Equal("templates", remove);
	}

	/// <summary>
	/// Verifies that the verbs that change one template check their scope first and name it, even when the name and the content are missing too: the order of the checks is the scope, the name, the content.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	[Theory]
	[InlineData(IOS)]
	[InlineData(XR)]
	[InlineData(NXOS)]
	[InlineData(ASA)]
	public void TheTemplateVerbsOfOnePlatform_WithAMissingScope_ThrowAndNameTheScopeArgumentFirst(string key)
	{
		// Act
		string? update = Assert.Throws<ArgumentNullException>(() => UpdateOne(null!, key, null!, null!)).ParamName;
		string? remove = Assert.Throws<ArgumentNullException>(() => RemoveTemplateOne(null!, key, null!)).ParamName;

		// Assert
		Assert.Equal("templates", update);
		Assert.Equal("templates", remove);
	}

	/// <summary>
	/// Verifies that the verbs that change one template refuse a missing name with an <see cref="ArgumentNullException"/> that names it, and a blank name (empty, spaces, a tab and line ends) with an <see cref="ArgumentException"/> that names it, before they read the content and
	/// before any call on the scope.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	[Theory]
	[InlineData(IOS)]
	[InlineData(XR)]
	[InlineData(NXOS)]
	[InlineData(ASA)]
	public void TheTemplateVerbsOfOnePlatform_WithAMissingOrBlankName_ThrowAndNameTheNameArgumentBeforeAnyCall(string key)
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();

		// Act
		string?[] missing =
		[
			Assert.Throws<ArgumentNullException>(() => UpdateOne(scope, key, null!, null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => RemoveTemplateOne(scope, key, null!)).ParamName,
		];
		string?[] blank =
		[
			Assert.Throws<ArgumentException>(() => UpdateOne(scope, key, string.Empty, "content")).ParamName,
			Assert.Throws<ArgumentException>(() => UpdateOne(scope, key, "  ", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => UpdateOne(scope, key, "\t\r\n", "content")).ParamName,
			Assert.Throws<ArgumentException>(() => RemoveTemplateOne(scope, key, string.Empty)).ParamName,
			Assert.Throws<ArgumentException>(() => RemoveTemplateOne(scope, key, "  ")).ParamName,
			Assert.Throws<ArgumentException>(() => RemoveTemplateOne(scope, key, "\t\r\n")).ParamName,
		];

		// Assert
		Assert.All(missing, static name => Assert.Equal("name", name));
		Assert.All(blank, static name => Assert.Equal("name", name));
		Assert.Empty(scope.Calls);
	}

	/// <summary>
	/// Verifies that the verb that updates a template refuses a missing content with an <see cref="ArgumentNullException"/> that names it, and makes no call on the scope.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	[Theory]
	[InlineData(IOS)]
	[InlineData(XR)]
	[InlineData(NXOS)]
	[InlineData(ASA)]
	public void UpdateTheTemplateVerbOfOnePlatform_WithAMissingContent_ThrowsAndNamesTheContentArgumentBeforeAnyCall(string key)
	{
		// Arrange
		CiscoTemplateRecordingScope scope = new();

		// Act
		string? contentName = Assert.Throws<ArgumentNullException>(() => UpdateOne(scope, key, "cisco_template_show_version", null!)).ParamName;

		// Assert
		Assert.Equal("content", contentName);
		Assert.Empty(scope.Calls);
	}
}
