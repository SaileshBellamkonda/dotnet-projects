// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// A set of templates that a package ships for one or more platforms, in one variant for each format it is written in.
/// </summary>
/// <remarks>
/// <para>
/// A pack is the unit that a verb adds to a template engine (<see cref="ITemplatesBuilder.AddPack"/>) and that another verb removes (<see cref="ITemplatesBuilder.RemovePack"/>). It names the platforms it serves and nothing else:
/// the engine decides how the content of a variant is read. A pack with no variant in a format the engine reads, and no content of the engine's own for a platform of the pack, serves nothing for that platform; that is reported as a
/// problem when the engine is registered (<see cref="TemplateEngineRegistration.AddTo"/>), not skipped silently.
/// </para>
/// </remarks>
/// <param name="Id">The id of the pack, which identifies it for removal and in a report: one to 64 letters, digits, dots, hyphens or underscores.</param>
/// <param name="Platforms">The template platforms the pack serves, for example the name that a driver lists in <see cref="DeviceDriver.GetTemplatePlatforms(string)"/>.</param>
/// <param name="Variants">The content of the pack, one variant for each format.</param>
public sealed record TemplatePack(string Id, IReadOnlyList<string> Platforms, IReadOnlyList<TemplateVariant> Variants);
