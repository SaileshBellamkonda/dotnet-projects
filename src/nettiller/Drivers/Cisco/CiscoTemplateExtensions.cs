// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The verbs of the Cisco package on the templates scope of a template engine: for each of the four platforms (IOS, IOS XR, NX-OS and the ASA) the verbs that add and remove its pack of templates and the verbs that replace and remove one template of the pack, and the verbs that add and remove the four packs together.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="ITemplatesBuilder"/>. They are called inside the callback that a verb of a template engine (for example <c>UseTextExtractTemplates</c>) takes. The package embeds 332 templates and their catalog, converted from
/// the upstream collection that the third-party notices of the package name, in the one format they are written in (<c>textextract</c>): 143 for <c>cisco_ios</c>, 82 for <c>cisco_nxos</c>, 64 for <c>cisco_xr</c> and 43 for <c>cisco_asa</c>. Each platform has a pack of its own, all four read from the one embedded folder, and each pack
/// serves its own platform only. The platforms <c>cisco_xe</c> and <c>cisco_ioswlc</c> have no templates of their own and fall back to those of <c>cisco_ios</c>. The templates are not part of the templates that an engine ships with, so a host that parses the output of a Cisco
/// device adds them here or through the umbrella package (<c>AddDefaultTemplates</c>); the engine serves a pack only while a driver that reads it is in the driver registry (<see cref="CiscoDriverExtensions"/>). An engine that reads no format the packs ship, and has no content of its own for the platform, reports a pack as a
/// problem when it starts, as for the pack of any package.
/// </para>
/// <para>
/// The verbs that change one template act on the template of the pack as the engine defines it, so a call before the pack is added changes nothing and says so. The package embeds the templates and reads them through <see cref="EmbeddedTemplateSource"/> only, so it has no reference to an engine.
/// </para>
/// <para>
/// The four packs read one source, so the TextExtract engine answers a template that is asked for by name, which has no platform, alike through each of them: the last change of the name that was made in any of the packs that are held
/// decides, also a change made through the verb of another platform. A lookup by platform and command sees the changes of its own pack only.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class CiscoTemplateExtensions
{
	/// <summary>The id of the pack of the IOS templates: the id with which the pack is added to the templates scope and with which it is removed again.</summary>
	public const string IOS_PACK_ID = "cisco-ios-templates";

	/// <summary>The id of the pack of the IOS XR templates: the id with which the pack is added to the templates scope and with which it is removed again.</summary>
	public const string XR_PACK_ID = "cisco-xr-templates";

	/// <summary>The id of the pack of the NX-OS templates: the id with which the pack is added to the templates scope and with which it is removed again.</summary>
	public const string NXOS_PACK_ID = "cisco-nxos-templates";

	/// <summary>The id of the pack of the ASA templates: the id with which the pack is added to the templates scope and with which it is removed again.</summary>
	public const string ASA_PACK_ID = "cisco-asa-templates";

	/// <summary>The owner the verbs of this package record: the full name of the assembly that defines them.</summary>
	internal const string OWNER = CiscoDriverExtensions.OWNER;

	/// <summary>The template platform of the templates of the IOS pack.</summary>
	internal const string IOS_PLATFORM = "cisco_ios";

	/// <summary>The template platform of the templates of the IOS XR pack.</summary>
	internal const string XR_PLATFORM = "cisco_xr";

	/// <summary>The template platform of the templates of the NX-OS pack.</summary>
	internal const string NXOS_PLATFORM = "cisco_nxos";

	/// <summary>The template platform of the templates of the ASA pack.</summary>
	internal const string ASA_PLATFORM = "cisco_asa";

	/// <summary>The id of the format that the templates are written in. The package has no reference to the engine that reads it, so the id is the one that the engine documents.</summary>
	internal const string FORMAT = "textextract";

	/// <summary>The start of the names of the embedded resources that hold the templates: the folder of the templates, as the project file names it.</summary>
	internal const string RESOURCE_PREFIX = "templates/";

	// One source for the four packs: the folder holds the templates and the catalog of all four platforms, and a pack serves its own platform only.
	private static readonly EmbeddedTemplateSource _source = new(typeof(CiscoTemplateExtensions).Assembly, RESOURCE_PREFIX);

	// One object for every call: adding the pack again is the same pack, so a repeated call changes nothing.
	private static readonly TemplatePack _iosPack = new(IOS_PACK_ID, [IOS_PLATFORM], [new TemplateVariant(FORMAT, 1, _source)]);

	// One object for every call: adding the pack again is the same pack, so a repeated call changes nothing.
	private static readonly TemplatePack _xrPack = new(XR_PACK_ID, [XR_PLATFORM], [new TemplateVariant(FORMAT, 1, _source)]);

	// One object for every call: adding the pack again is the same pack, so a repeated call changes nothing.
	private static readonly TemplatePack _nxosPack = new(NXOS_PACK_ID, [NXOS_PLATFORM], [new TemplateVariant(FORMAT, 1, _source)]);

	// One object for every call: adding the pack again is the same pack, so a repeated call changes nothing.
	private static readonly TemplatePack _asaPack = new(ASA_PACK_ID, [ASA_PLATFORM], [new TemplateVariant(FORMAT, 1, _source)]);

	/// <summary>Adds the pack of the IOS templates to the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The pack is added under the id <see cref="IOS_PACK_ID"/> and the owner of this package, for the platform <c>cisco_ios</c> (and, through its fallback, <c>cisco_xe</c> and <c>cisco_ioswlc</c>); adding it again replaces the pack with the same pack, so the call is safe to repeat.</remarks>
	public static ITemplatesBuilder AddCiscoIosTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.AddPack(OWNER, _iosPack);
	}

	/// <summary>Removes the pack of the IOS templates from the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The engine defines what the removal does; a scope that does not hold the pack gets information from the engine, and nothing changes.</remarks>
	public static ITemplatesBuilder RemoveCiscoIosTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.RemovePack(OWNER, IOS_PACK_ID);
	}

	/// <summary>Replaces one template of the IOS pack.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension, for example <c>cisco_ios_show_version</c>.</param>
	/// <param name="content">The new content, in the format that the templates are written in.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/>, <paramref name="name"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is changed for the platform <c>cisco_ios</c> under the owner of this package. The engine defines what an update of a template that the scope does not hold means; the TextExtract engine reports it as a problem.</remarks>
	public static ITemplatesBuilder UpdateCiscoIosTemplate(this ITemplatesBuilder templates, string name, string content)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(content);

		return templates.UpdateTemplate(OWNER, IOS_PLATFORM, name, content);
	}

	/// <summary>Removes one template of the IOS pack from what the engine serves.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is removed for the platform <c>cisco_ios</c> under the owner of this package. The engine defines what a removal of a template that the scope does not hold means; the TextExtract engine reports it as information.</remarks>
	public static ITemplatesBuilder RemoveCiscoIosTemplate(this ITemplatesBuilder templates, string name)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return templates.RemoveTemplate(OWNER, IOS_PLATFORM, name);
	}

	/// <summary>Adds the pack of the IOS XR templates to the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The pack is added under the id <see cref="XR_PACK_ID"/> and the owner of this package, for the platform <c>cisco_xr</c>; adding it again replaces the pack with the same pack, so the call is safe to repeat.</remarks>
	public static ITemplatesBuilder AddCiscoXrTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.AddPack(OWNER, _xrPack);
	}

	/// <summary>Removes the pack of the IOS XR templates from the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The engine defines what the removal does; a scope that does not hold the pack gets information from the engine, and nothing changes.</remarks>
	public static ITemplatesBuilder RemoveCiscoXrTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.RemovePack(OWNER, XR_PACK_ID);
	}

	/// <summary>Replaces one template of the IOS XR pack.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension, for example <c>cisco_xr_show_version</c>.</param>
	/// <param name="content">The new content, in the format that the templates are written in.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/>, <paramref name="name"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is changed for the platform <c>cisco_xr</c> under the owner of this package. The engine defines what an update of a template that the scope does not hold means; the TextExtract engine reports it as a problem.</remarks>
	public static ITemplatesBuilder UpdateCiscoXrTemplate(this ITemplatesBuilder templates, string name, string content)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(content);

		return templates.UpdateTemplate(OWNER, XR_PLATFORM, name, content);
	}

	/// <summary>Removes one template of the IOS XR pack from what the engine serves.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is removed for the platform <c>cisco_xr</c> under the owner of this package. The engine defines what a removal of a template that the scope does not hold means; the TextExtract engine reports it as information.</remarks>
	public static ITemplatesBuilder RemoveCiscoXrTemplate(this ITemplatesBuilder templates, string name)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return templates.RemoveTemplate(OWNER, XR_PLATFORM, name);
	}

	/// <summary>Adds the pack of the NX-OS templates to the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The pack is added under the id <see cref="NXOS_PACK_ID"/> and the owner of this package, for the platform <c>cisco_nxos</c>; adding it again replaces the pack with the same pack, so the call is safe to repeat.</remarks>
	public static ITemplatesBuilder AddCiscoNxosTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.AddPack(OWNER, _nxosPack);
	}

	/// <summary>Removes the pack of the NX-OS templates from the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The engine defines what the removal does; a scope that does not hold the pack gets information from the engine, and nothing changes.</remarks>
	public static ITemplatesBuilder RemoveCiscoNxosTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.RemovePack(OWNER, NXOS_PACK_ID);
	}

	/// <summary>Replaces one template of the NX-OS pack.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension, for example <c>cisco_nxos_show_version</c>.</param>
	/// <param name="content">The new content, in the format that the templates are written in.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/>, <paramref name="name"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is changed for the platform <c>cisco_nxos</c> under the owner of this package. The engine defines what an update of a template that the scope does not hold means; the TextExtract engine reports it as a problem.</remarks>
	public static ITemplatesBuilder UpdateCiscoNxosTemplate(this ITemplatesBuilder templates, string name, string content)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(content);

		return templates.UpdateTemplate(OWNER, NXOS_PLATFORM, name, content);
	}

	/// <summary>Removes one template of the NX-OS pack from what the engine serves.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is removed for the platform <c>cisco_nxos</c> under the owner of this package. The engine defines what a removal of a template that the scope does not hold means; the TextExtract engine reports it as information.</remarks>
	public static ITemplatesBuilder RemoveCiscoNxosTemplate(this ITemplatesBuilder templates, string name)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return templates.RemoveTemplate(OWNER, NXOS_PLATFORM, name);
	}

	/// <summary>Adds the pack of the ASA templates to the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The pack is added under the id <see cref="ASA_PACK_ID"/> and the owner of this package, for the platform <c>cisco_asa</c>; adding it again replaces the pack with the same pack, so the call is safe to repeat.</remarks>
	public static ITemplatesBuilder AddCiscoAsaTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.AddPack(OWNER, _asaPack);
	}

	/// <summary>Removes the pack of the ASA templates from the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The engine defines what the removal does; a scope that does not hold the pack gets information from the engine, and nothing changes.</remarks>
	public static ITemplatesBuilder RemoveCiscoAsaTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.RemovePack(OWNER, ASA_PACK_ID);
	}

	/// <summary>Replaces one template of the ASA pack.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension, for example <c>cisco_asa_show_version</c>.</param>
	/// <param name="content">The new content, in the format that the templates are written in.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/>, <paramref name="name"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is changed for the platform <c>cisco_asa</c> under the owner of this package. The engine defines what an update of a template that the scope does not hold means; the TextExtract engine reports it as a problem.</remarks>
	public static ITemplatesBuilder UpdateCiscoAsaTemplate(this ITemplatesBuilder templates, string name, string content)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(content);

		return templates.UpdateTemplate(OWNER, ASA_PLATFORM, name, content);
	}

	/// <summary>Removes one template of the ASA pack from what the engine serves.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is removed for the platform <c>cisco_asa</c> under the owner of this package. The engine defines what a removal of a template that the scope does not hold means; the TextExtract engine reports it as information.</remarks>
	public static ITemplatesBuilder RemoveCiscoAsaTemplate(this ITemplatesBuilder templates, string name)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return templates.RemoveTemplate(OWNER, ASA_PLATFORM, name);
	}

	/// <summary>Adds the four packs of the Cisco templates to the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The same as <see cref="AddCiscoIosTemplates"/>, <see cref="AddCiscoXrTemplates"/>, <see cref="AddCiscoNxosTemplates"/> and <see cref="AddCiscoAsaTemplates"/>, in that order.</remarks>
	public static ITemplatesBuilder AddCiscoTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.AddCiscoIosTemplates().AddCiscoXrTemplates().AddCiscoNxosTemplates().AddCiscoAsaTemplates();
	}

	/// <summary>Removes the four packs of the Cisco templates from the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The same as <see cref="RemoveCiscoIosTemplates"/>, <see cref="RemoveCiscoXrTemplates"/>, <see cref="RemoveCiscoNxosTemplates"/> and <see cref="RemoveCiscoAsaTemplates"/>, in that order; a scope that does not hold a pack gets information from the engine for it.</remarks>
	public static ITemplatesBuilder RemoveCiscoTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.RemoveCiscoIosTemplates().RemoveCiscoXrTemplates().RemoveCiscoNxosTemplates().RemoveCiscoAsaTemplates();
	}
}
