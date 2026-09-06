// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The content of a <see cref="TemplatePack"/> in one format: what an engine that reads the format builds its templates from.
/// </summary>
/// <remarks>
/// <para>
/// A pack can carry several variants of the same templates, one for each format, so that an engine takes the variant it reads and skips the others. An engine reads a pack only through a variant whose
/// <see cref="Format"/> is one of the formats it reads (<see cref="ITemplatesBuilder.ReadableFormats"/>), compared ignoring case. The format version is checked when the variant is made: a variant of any other version is refused,
/// with fixed text that does not repeat the value.
/// </para>
/// </remarks>
/// <param name="Format">The id of the content format, which names the engine that reads it: one to 64 letters, digits, dots, hyphens or underscores.</param>
/// <param name="FormatVersion">The version of the format: 1, 2 or 3.</param>
/// <param name="Source">The reader of the resources that hold the content.</param>
public sealed record TemplateVariant(string Format, int FormatVersion, ITemplateSource Source)
{
	private const string FORMAT_VERSION_MESSAGE = "The format version of a template variant must be 1, 2 or 3.";

	/// <summary>Gets the version of the format.</summary>
	/// <value>1, 2 or 3.</value>
	/// <exception cref="ArgumentOutOfRangeException">The constructor throws it when the version is not 1, 2 or 3; the property has no setter, so a version is never changed afterwards.</exception>
	public int FormatVersion { get; } = FormatVersion is 1 or 2 or 3 ? FormatVersion : throw new ArgumentOutOfRangeException(nameof(FormatVersion), FORMAT_VERSION_MESSAGE);
}
