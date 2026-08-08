// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.TextExtract;

/// <summary>
/// The outcome of reading a catalog: the catalog when it is valid, and every diagnostic found.
/// </summary>
/// <remarks>
/// <para>
/// A catalog with any error diagnostic is rejected as a whole. Warnings and infos accompany a valid catalog. The type is
/// immutable and its equality is not part of the contract.
/// </para>
/// </remarks>
/// <seealso cref="TemplateCatalog.Parse"/>
public sealed class CatalogParseResult
{
	/// <summary>
	/// Initializes a result.
	/// </summary>
	/// <param name="catalog">The catalog; <see langword="null"/> when the diagnostics hold an error.</param>
	/// <param name="diagnostics">The diagnostics in the order of the specification.</param>
	internal CatalogParseResult(TemplateCatalog? catalog, IReadOnlyList<Diagnostic> diagnostics)
	{
		Catalog = catalog;
		Diagnostics = diagnostics;
	}

	/// <summary>
	/// Gets a value indicating whether the catalog was read without an error diagnostic.
	/// </summary>
	/// <value><see langword="true"/> exactly when <see cref="Catalog"/> is not <see langword="null"/>.</value>
	[MemberNotNullWhen(true, nameof(Catalog))]
	public bool Succeeded => Catalog is not null;

	/// <summary>
	/// Gets the catalog.
	/// </summary>
	/// <value>The immutable catalog; <see langword="null"/> when <see cref="Succeeded"/> is <see langword="false"/>.</value>
	public TemplateCatalog? Catalog { get; }

	/// <summary>
	/// Gets every diagnostic found while the catalog was read.
	/// </summary>
	/// <value>A read-only list sorted by line, then column, then code.</value>
	public IReadOnlyList<Diagnostic> Diagnostics { get; }
}
