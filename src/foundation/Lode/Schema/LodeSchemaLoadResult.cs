// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;

namespace GoldBull.Lode.Schema;

/// <summary>
/// What loading a schema gave.
/// </summary>
public sealed class LodeSchemaLoadResult
{
	internal LodeSchemaLoadResult(LodeSchema? schema, IReadOnlyList<LodeDiagnostic> diagnostics)
	{
		Schema = schema;
		Diagnostics = diagnostics;
	}

	/// <summary>Gets the schema.</summary>
	/// <value><see langword="null"/> when there is an error: such a schema validates nothing.</value>
	public LodeSchema? Schema { get; }

	/// <summary>Gets the diagnostics.</summary>
	/// <value>By line, column and code.</value>
	public IReadOnlyList<LodeDiagnostic> Diagnostics { get; }
}
