// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Schema;

/// <summary>
/// What a schema is loaded and used with.
/// </summary>
public sealed class LodeSchemaOptions
{
	/// <summary>Gets the type that values are validated against.</summary>
	/// <value>A type at the root of the schema. The default is <see langword="null"/>.</value>
	public string? TypeName { get; init; }

	/// <summary>Gets the limits of loading and of each validation.</summary>
	/// <value>The default is <see langword="null"/>, for the default limits.</value>
	public LodeLimits? Limits { get; init; }

	/// <summary>Gets the name of the schema document, which its diagnostics carry.</summary>
	/// <value>The default is <see langword="null"/>.</value>
	public string? SourceName { get; init; }

	/// <summary>Gets what loads the documents that the schema imports.</summary>
	/// <value>The default is <see langword="null"/>, which loads nothing.</value>
	public ILodeImportResolver? ImportResolver { get; init; }

	/// <summary>Gets what loads the schema that a document names.</summary>
	/// <value>
	/// Used by <see cref="LodeSchema.ValidateReferencedAsync"/> alone. The default is <see langword="null"/>, which loads
	/// nothing.
	/// </value>
	public ILodeSchemaResolver? SchemaResolver { get; init; }
}
