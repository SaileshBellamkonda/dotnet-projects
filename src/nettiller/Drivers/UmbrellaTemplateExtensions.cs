// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// The verbs of the umbrella package on the templates scope of a template engine: the verb that adds the default templates and the verb that removes them.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="ITemplatesBuilder"/>. They are called inside the callback that a verb of a template engine (for example <c>UseTextExtractTemplates</c>) takes. The package holds
/// the verbs only: the templates are in the packages of the vendors, and the verbs of this package call the verbs of those packages. <c>AddDefaultTemplates</c> adds the pack of every vendor package that the umbrella references except the experimental one (Huawei, whose pack only the verbs of its own package add), which today are the
/// MikroTik pack (<see cref="MikroTikTemplateExtensions.AddMikroTikTemplates"/>), the PaloAlto pack (<see cref="PaloAltoTemplateExtensions.AddPaloAltoTemplates"/>), the Juniper pack (<see cref="JuniperTemplateExtensions.AddJuniperTemplates"/>), the Fortinet pack (<see cref="FortinetTemplateExtensions.AddFortinetTemplates"/>), the Linux pack (<see cref="LinuxTemplateExtensions.AddLinuxTemplates"/>), the Vyos pack (<see cref="VyosTemplateExtensions.AddVyosTemplates"/>) the Arista pack (<see cref="AristaTemplateExtensions.AddAristaTemplates"/>) and the four packs of the Cisco package (<see cref="CiscoTemplateExtensions.AddCiscoTemplates"/>), and <c>RemoveDefaultTemplates</c> removes them again. The packs that the first verb adds are packs of a group: it marks each of them
/// (<see cref="TemplatePackGroups.Mark"/>), so the engine counts the platforms of a pack as content of its own and not as a platform that the host asked for by name, and a host that applies the verb to two engines starts. A host that needs one vendor only
/// references that vendor package and calls its verb, and the pack that it adds that way is an explicit claim. The templates that are still part of the template engine are there whether or not the verbs are called.
/// </para>
/// </remarks>
public static class UmbrellaTemplateExtensions
{
	/// <summary>The full name of the assembly that defines the verbs of this package. The verbs record nothing themselves: the packs are added with the verbs of the vendor packages, which record under the owner of their own package.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Drivers";

	/// <summary>Adds the default templates to the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call adds the pack of every vendor package of the umbrella that is not experimental, with the verb of that package, which today are the MikroTik pack (<see cref="MikroTikTemplateExtensions.AddMikroTikTemplates"/>), the PaloAlto pack (<see cref="PaloAltoTemplateExtensions.AddPaloAltoTemplates"/>), the Juniper pack (<see cref="JuniperTemplateExtensions.AddJuniperTemplates"/>), the Fortinet pack (<see cref="FortinetTemplateExtensions.AddFortinetTemplates"/>), the Linux pack (<see cref="LinuxTemplateExtensions.AddLinuxTemplates"/>), the Vyos pack (<see cref="VyosTemplateExtensions.AddVyosTemplates"/>) the Arista pack (<see cref="AristaTemplateExtensions.AddAristaTemplates"/>) and the four Cisco packs (<see cref="CiscoTemplateExtensions.AddCiscoIosTemplates"/>, <see cref="CiscoTemplateExtensions.AddCiscoXrTemplates"/>, <see cref="CiscoTemplateExtensions.AddCiscoNxosTemplates"/> and <see cref="CiscoTemplateExtensions.AddCiscoAsaTemplates"/>), in that order, and marks each as a pack of a group (<see cref="TemplatePackGroups.Mark"/>).
	/// A repeated call adds the same packs again, which the engine holds once. The templates that belong to the engine itself are served whether or not the call is made.
	/// </remarks>
	public static ITemplatesBuilder AddDefaultTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		// The vendor verb returns this same builder (a pack verb returns the scope it was called on), so its return value is not needed: the mark is made on the scope instance that the engine handed to the callback, which is the instance that its registration receives.
		_ = templates.AddMikroTikTemplates();
		_ = TemplatePackGroups.Mark(templates, MikroTikTemplateExtensions.PACK_ID);
		_ = templates.AddPaloAltoTemplates();
		_ = TemplatePackGroups.Mark(templates, PaloAltoTemplateExtensions.PACK_ID);
		_ = templates.AddJuniperTemplates();
		_ = TemplatePackGroups.Mark(templates, JuniperTemplateExtensions.PACK_ID);
		_ = templates.AddFortinetTemplates();
		_ = TemplatePackGroups.Mark(templates, FortinetTemplateExtensions.PACK_ID);
		_ = templates.AddLinuxTemplates();
		_ = TemplatePackGroups.Mark(templates, LinuxTemplateExtensions.PACK_ID);
		_ = templates.AddVyosTemplates();
		_ = TemplatePackGroups.Mark(templates, VyosTemplateExtensions.PACK_ID);
		_ = templates.AddAristaTemplates();
		_ = TemplatePackGroups.Mark(templates, AristaTemplateExtensions.PACK_ID);
		_ = templates.AddCiscoIosTemplates();
		_ = TemplatePackGroups.Mark(templates, CiscoTemplateExtensions.IOS_PACK_ID);
		_ = templates.AddCiscoXrTemplates();
		_ = TemplatePackGroups.Mark(templates, CiscoTemplateExtensions.XR_PACK_ID);
		_ = templates.AddCiscoNxosTemplates();
		_ = TemplatePackGroups.Mark(templates, CiscoTemplateExtensions.NXOS_PACK_ID);
		_ = templates.AddCiscoAsaTemplates();
		return TemplatePackGroups.Mark(templates, CiscoTemplateExtensions.ASA_PACK_ID);
	}

	/// <summary>Removes the default templates from the templates scope.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same <paramref name="templates"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The call removes the pack of every vendor package that <see cref="AddDefaultTemplates"/> adds, with the verb of that package, which today are the MikroTik pack (<see cref="MikroTikTemplateExtensions.RemoveMikroTikTemplates"/>), the PaloAlto pack (<see cref="PaloAltoTemplateExtensions.RemovePaloAltoTemplates"/>), the Juniper pack (<see cref="JuniperTemplateExtensions.RemoveJuniperTemplates"/>), the Fortinet pack (<see cref="FortinetTemplateExtensions.RemoveFortinetTemplates"/>), the Linux pack (<see cref="LinuxTemplateExtensions.RemoveLinuxTemplates"/>), the Vyos pack (<see cref="VyosTemplateExtensions.RemoveVyosTemplates"/>) the Arista pack (<see cref="AristaTemplateExtensions.RemoveAristaTemplates"/>) and the four Cisco packs (<see cref="CiscoTemplateExtensions.RemoveCiscoTemplates"/>), in that order. The engine defines what the removal means, and tells a host that does not hold the pack. The templates that belong to the engine itself are not removed, and neither is an experimental pack that the host added.</remarks>
	public static ITemplatesBuilder RemoveDefaultTemplates(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		return templates.RemoveMikroTikTemplates().RemovePaloAltoTemplates().RemoveJuniperTemplates().RemoveFortinetTemplates().RemoveLinuxTemplates().RemoveVyosTemplates().RemoveAristaTemplates().RemoveCiscoTemplates();
	}
}
