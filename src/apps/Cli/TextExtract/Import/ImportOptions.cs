// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// The options of a conversion of a legacy template or a legacy index.
/// </summary>
/// <remarks>
/// <para>
/// The options are required: <see cref="LegacyTemplateImporter.Convert"/> and <see cref="LegacyIndexImporter.Convert"/>
/// have no defaulted parameter, and neither has <see cref="SourcePath"/> or <see cref="UpstreamTag"/> a default. The
/// change notice at the top of a converted file is a licence obligation, so the caller must say where the legacy text
/// comes from. With <see cref="IncludeNotice"/> set to <see langword="false"/> the two strings are not examined; the
/// caller still assigns them, and empty strings do.
/// </para>
/// </remarks>
internal sealed record ImportOptions
{
	/// <summary>
	/// Gets the path of the legacy file inside the upstream release, written into the change notice.
	/// </summary>
	/// <value>
	/// The path relative to the release root with <c>/</c> separators, for example
	/// <c>ntc_templates/templates/cisco_ios_show_version.textfsm</c>. It is inserted verbatim. When
	/// <see cref="IncludeNotice"/> is <see langword="true"/> it must not be <see langword="null"/> (an
	/// <see cref="ArgumentNullException"/>), empty, have leading or trailing blanks or contain a control character (an
	/// <see cref="ArgumentException"/>).
	/// </value>
	internal required string SourcePath { get; init; }

	/// <summary>
	/// Gets the release tag of the upstream collection, written into the change notice.
	/// </summary>
	/// <value>
	/// The tag, for example <c>v9.3.0</c>. When <see cref="IncludeNotice"/> is <see langword="true"/> it must not be
	/// <see langword="null"/> (an <see cref="ArgumentNullException"/>), empty, have leading or trailing blanks or contain a
	/// control character (an <see cref="ArgumentException"/>).
	/// </value>
	internal required string UpstreamTag { get; init; }

	/// <summary>
	/// Gets a value indicating whether the converted text starts with the four comment lines of the change notice.
	/// </summary>
	/// <value><see langword="true"/> by default.</value>
	internal bool IncludeNotice { get; init; } = true;

	/// <summary>
	/// Gets the limits of the verification parse of a converted template, and of the size check of a legacy template.
	/// </summary>
	/// <value>The limits; <see cref="TemplateLimits.Default"/> by default.</value>
	/// <remarks>
	/// A legacy template longer than <see cref="TemplateLimits.MaxTemplateChars"/> is rejected up front. The importer's
	/// own checks of names use the fixed limit of 64 characters whatever <see cref="TemplateLimits.MaxNameChars"/> says;
	/// a lower limit is applied by the verification parse to the produced text.
	/// </remarks>
	internal TemplateLimits Limits { get; init; } = TemplateLimits.Default;

	/// <summary>
	/// Gets the limits of the verification parse of a converted index, and of the size check of a legacy index.
	/// </summary>
	/// <value>The options; <see cref="CatalogOptions.Default"/> by default.</value>
	/// <remarks>
	/// The property has the type of the options that <see cref="TemplateCatalog.Parse"/> takes: they hold the catalog
	/// limits together with the timeout and the pattern length that the verification parse of an index needs. A legacy
	/// index longer than <see cref="CatalogOptions.MaxCatalogChars"/> is rejected up front.
	/// </remarks>
	internal CatalogOptions CatalogLimits { get; init; } = CatalogOptions.Default;
}
