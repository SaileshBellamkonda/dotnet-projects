// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// The outcome of converting a legacy template or a legacy index: the converted text when no error was found, and every
/// diagnostic.
/// </summary>
/// <remarks>
/// <para>
/// The diagnostics of the importer itself come first, sorted by line, then column, then code, and refer to the legacy
/// text; the diagnostics of the verification parse of the produced text follow in the order of the reader and refer to the
/// produced text. The type is immutable and its equality is not part of the contract.
/// </para>
/// </remarks>
/// <seealso cref="LegacyTemplateImporter"/>
/// <seealso cref="LegacyIndexImporter"/>
internal sealed class ImportResult
{
	/// <summary>
	/// Initializes a result.
	/// </summary>
	/// <param name="text">The converted text; <see langword="null"/> when the diagnostics hold an error.</param>
	/// <param name="diagnostics">The diagnostics in the order of the specification.</param>
	internal ImportResult(string? text, IReadOnlyList<Diagnostic> diagnostics)
	{
		Text = text;
		Diagnostics = diagnostics;
	}

	/// <summary>
	/// Gets a value indicating whether the conversion produced a text without an error diagnostic.
	/// </summary>
	/// <value><see langword="true"/> exactly when <see cref="Text"/> is not <see langword="null"/>.</value>
	[MemberNotNullWhen(true, nameof(Text))]
	internal bool Succeeded => Text is not null;

	/// <summary>
	/// Gets the converted text.
	/// </summary>
	/// <value>
	/// The text of the template or catalog, every line ended by a line feed; <see langword="null"/> when
	/// <see cref="Succeeded"/> is <see langword="false"/>.
	/// </value>
	internal string? Text { get; }

	/// <summary>
	/// Gets every diagnostic found while the legacy text was converted and the produced text was verified.
	/// </summary>
	/// <value>A read-only list; only warnings and infos when the conversion succeeded.</value>
	internal IReadOnlyList<Diagnostic> Diagnostics { get; }
}
