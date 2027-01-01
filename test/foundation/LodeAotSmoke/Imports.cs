// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AotSmoke;

/// <summary>
/// The one document that the sample imports.
/// </summary>
internal sealed class Imports : ILodeImportResolver
{
	/// <inheritdoc/>
	public ValueTask<LodeImportResult> ResolveAsync(string reference, string? importingSource, int maxBytes, CancellationToken cancellationToken = default)
		=> ValueTask.FromResult(reference == "base.lode" ? LodeImportResult.Loaded("offset: 1; map: {a: 1}"u8.ToArray(), reference) : LodeImportResult.NotFound);
}
