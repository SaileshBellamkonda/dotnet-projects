// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Converts a template of the legacy line-oriented format (Value lines, state headers and caret-anchored rules with arrow
/// actions) into TextExtract template text.
/// </summary>
/// <remarks>
/// <para>
/// The importer is deterministic: the same legacy text and options give byte-identical output, and nothing depends on a
/// clock, the environment or the culture. It rejects what it cannot translate faithfully instead of guessing, reports
/// every problem of the legacy text as a diagnostic (never as an exception), and checks its own output by reading it with
/// <see cref="TextExtractTemplate.Parse"/>. The produced text uses line feeds, ends with a final newline and starts with
/// the change notice when <see cref="ImportOptions.IncludeNotice"/> is <see langword="true"/>.
/// </para>
/// </remarks>
/// <seealso cref="LegacyIndexImporter"/>
/// <seealso cref="ImportOptions"/>
internal static class LegacyTemplateImporter
{
	/// <summary>
	/// Converts a legacy template.
	/// </summary>
	/// <param name="legacyTemplate">The legacy text; it may be empty or blank, which is reported as a diagnostic.</param>
	/// <param name="options">The source path, the release tag, the notice switch and the limits of the verification parse.</param>
	/// <returns>
	/// A result that holds the converted text when no error diagnostic was found, and in every case the diagnostics of the
	/// importer sorted by line, then column, then code, followed by those of the verification parse.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="legacyTemplate"/> or <paramref name="options"/> is <see langword="null"/>; also, naming the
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
	/// A legacy text longer than <see cref="TemplateLimits.MaxTemplateChars"/> is rejected up front with the reader's
	/// <c>TX0001</c> and nothing else is examined. A leading byte-order mark is dropped. The method takes no cancellation
	/// token: its work is bounded by that limit.
	/// </para>
	/// </remarks>
	internal static ImportResult Convert(string legacyTemplate, ImportOptions options)
	{
		ArgumentNullException.ThrowIfNull(legacyTemplate);
		ArgumentNullException.ThrowIfNull(options);

		LegacyImportGuard.Validate(options);

		return LegacyTemplateConversion.Convert(legacyTemplate, options);
	}
}
