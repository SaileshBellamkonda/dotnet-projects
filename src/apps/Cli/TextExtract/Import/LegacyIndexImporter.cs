// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Converts the index file of the legacy template collection (a column header line followed by one entry per line) into
/// TextExtract catalog text.
/// </summary>
/// <remarks>
/// <para>
/// Each entry becomes an <c>entry</c> line whose templates are the names of the legacy template field without their
/// <c>.textfsm</c> suffix (several names joined by colons form a template set), whose platform pattern is the legacy
/// platform field and whose command pattern is the legacy command field with its <c>[[...]]</c> completion groups
/// expanded. The hostname column must match every host. The importer is deterministic, reports every problem of the legacy
/// text as a diagnostic (never as an exception) and checks its own output by reading it with
/// <see cref="TemplateCatalog.Parse"/>.
/// </para>
/// </remarks>
/// <seealso cref="LegacyTemplateImporter"/>
/// <seealso cref="ImportOptions"/>
internal static class LegacyIndexImporter
{
	/// <summary>
	/// Converts a legacy index.
	/// </summary>
	/// <param name="legacyIndex">The legacy text; it may be empty or blank, which is reported as a diagnostic.</param>
	/// <param name="options">The source path, the release tag, the notice switch and the limits of the verification parse.</param>
	/// <returns>
	/// A result that holds the converted text when no error diagnostic was found, and in every case the diagnostics of the
	/// importer sorted by line, then column, then code, followed by those of the verification parse.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="legacyIndex"/> or <paramref name="options"/> is <see langword="null"/>; also, naming the
	/// property, when <see cref="ImportOptions.Limits"/> or <see cref="ImportOptions.CatalogLimits"/> is <see langword="null"/>
	/// or when <see cref="ImportOptions.IncludeNotice"/> is <see langword="true"/> and
	/// <see cref="ImportOptions.SourcePath"/> or <see cref="ImportOptions.UpstreamTag"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// Thrown, naming the property, when <see cref="ImportOptions.IncludeNotice"/> is <see langword="true"/> and
	/// <see cref="ImportOptions.SourcePath"/> or <see cref="ImportOptions.UpstreamTag"/> is not null but empty, has leading
	/// or trailing blanks or contains a control character.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <see cref="ImportOptions.Limits"/> or
	/// <see cref="ImportOptions.CatalogLimits"/> is zero or negative or a timeout is outside the valid range.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A legacy text longer than <see cref="CatalogOptions.MaxCatalogChars"/> is rejected up front with the reader's
	/// <c>TX0001</c> and nothing else is examined. A leading byte-order mark is dropped. The method takes no cancellation
	/// token: its work is bounded by that limit.
	/// </para>
	/// </remarks>
	internal static ImportResult Convert(string legacyIndex, ImportOptions options)
	{
		ArgumentNullException.ThrowIfNull(legacyIndex);
		ArgumentNullException.ThrowIfNull(options);

		LegacyImportGuard.Validate(options);

		return LegacyIndexConversion.Convert(legacyIndex, options);
	}
}
