// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// The verbs of the Huawei package on the templates scope of a template engine: the verbs that add and remove the pack of the templates of Huawei VRP, and the verbs that replace and remove one template of the pack.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Experimental</strong> — the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
/// </para>
/// <para>
/// A static class because its members are extension methods on <see cref="ITemplatesBuilder"/>. They are called inside the callback that a verb of a template engine (for example <c>UseTextExtractTemplates</c>) takes. The pack holds the templates that the
/// package embeds, 38 templates and their catalog, converted from the upstream collection that the third-party notices of the package name, for the platform <c>huawei_vrp</c>, in the one format they are written in (<c>textextract</c>). The platform <c>huawei_vrpv8</c> has no
/// templates of its own and falls back to this platform. They are not part of the templates that an engine ships with, so a host that parses the output of a Huawei device adds them here or through the umbrella package (<c>AddDefaultTemplates</c>); the engine serves
/// them only while a driver that reads them is in the driver registry: the driver of VRP (<see cref="HuaweiDriverExtensions.AddHuaweiDriver"/>), or the driver of VRPv8 (<see cref="HuaweiDriverExtensions.AddHuaweiVrpv8Driver"/>), which falls back to them, unless the driver of VRP was removed on its own from a host that added both (see <see cref="HuaweiDriverExtensions.RemoveHuaweiDriver"/>): the driver of VRPv8 then reads no templates of the pack. An engine that reads no
/// format the pack ships, and has no content of its own for the platform, reports the pack as a problem when it starts, as for the pack of any package.
/// </para>
/// <para>
/// The two verbs that change one template act on the template of the pack as the engine defines it, so a call before the pack is added changes nothing and says so. The package embeds the templates and reads them through
/// <see cref="EmbeddedTemplateSource"/> only, so it has no reference to an engine.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class HuaweiTemplateExtensions
{
	/// <summary>The id of the pack of the templates: the id with which the pack is added to the templates scope and with which it is removed again.</summary>
	public const string PACK_ID = "huawei-templates";

	/// <summary>The owner the verbs of this package record: the full name of the assembly that defines them.</summary>
	internal const string OWNER = HuaweiDriverExtensions.OWNER;

	/// <summary>The template platform of the templates of the pack.</summary>
	internal const string PLATFORM = "huawei_vrp";

	/// <summary>The id of the format that the templates are written in. The package has no reference to the engine that reads it, so the id is the one that the engine documents.</summary>
	internal const string FORMAT = "textextract";

	/// <summary>The start of the names of the embedded resources that hold the templates: the folder of the templates, as the project file names it.</summary>
	internal const string RESOURCE_PREFIX = "templates/";

	// One object for every call: adding the pack again is the same pack, so a repeated call changes nothing.
	private static readonly TemplatePack _pack = new(PACK_ID, [PLATFORM], [new TemplateVariant(FORMAT, 1, new EmbeddedTemplateSource(typeof(HuaweiTemplateExtensions).Assembly, RESOURCE_PREFIX))]);

	/// <summary>Adds the pack of the Huawei VRP templates to the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <strong>Experimental</strong> — the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
	/// </para>
	/// <para>
	/// The pack is added under the id <see cref="PACK_ID"/> and the owner of this package; adding it again replaces the pack with the same pack, so the call is safe to repeat.
	/// </para>
	/// </remarks>
	public static ITemplatesBuilder AddHuaweiTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.AddPack(OWNER, _pack);
	}

	/// <summary>Removes the pack of the Huawei VRP templates from the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The engine defines what the removal does; a scope that does not hold the pack gets information from the engine, and nothing changes.</remarks>
	public static ITemplatesBuilder RemoveHuaweiTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.RemovePack(OWNER, PACK_ID);
	}

	/// <summary>Replaces one template of the Huawei VRP pack.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension, for example <c>huawei_vrp_display_version</c>.</param>
	/// <param name="content">The new content, in the format that the templates are written in.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/>, <paramref name="name"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is changed for the platform <c>huawei_vrp</c> under the owner of this package. The engine defines what an update of a template that the scope does not hold means; the TextExtract engine reports it as a problem.</remarks>
	public static ITemplatesBuilder UpdateHuaweiTemplate(this ITemplatesBuilder templates, string name, string content)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(content);

		return templates.UpdateTemplate(OWNER, PLATFORM, name, content);
	}

	/// <summary>Removes one template of the Huawei VRP pack from what the engine serves.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="name">The name of the template, without its extension.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	/// <remarks>The template is removed for the platform <c>huawei_vrp</c> under the owner of this package. The engine defines what a removal of a template that the scope does not hold means; the TextExtract engine reports it as information.</remarks>
	public static ITemplatesBuilder RemoveHuaweiTemplate(this ITemplatesBuilder templates, string name)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return templates.RemoveTemplate(OWNER, PLATFORM, name);
	}
}
