// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Names the template or catalog that a group of diagnostics belongs to.
/// </summary>
/// <remarks>
/// <para>
/// Template sets and libraries run or read several templates and report their diagnostics together; the
/// <see cref="Diagnostic.Source"/> of each diagnostic then says which template it comes from.
/// </para>
/// </remarks>
internal static class DiagnosticSources
{
	/// <summary>
	/// Returns the diagnostics with their source set to a name.
	/// </summary>
	/// <param name="diagnostics">The diagnostics to name.</param>
	/// <param name="source">The name to store, or <see langword="null"/> to leave the diagnostics as they are.</param>
	/// <returns>
	/// <paramref name="diagnostics"/> itself when <paramref name="source"/> is <see langword="null"/> or the list is
	/// empty; otherwise a new read-only list in the same order.
	/// </returns>
	internal static IReadOnlyList<Diagnostic> Stamp(IReadOnlyList<Diagnostic> diagnostics, string? source)
	{
		if (source is null || diagnostics.Count == 0)
		{
			return diagnostics;
		}

		Diagnostic[] stamped = new Diagnostic[diagnostics.Count];
		for (int i = 0; i < stamped.Length; i++)
		{
			stamped[i] = diagnostics[i] with { Source = source };
		}

		return Array.AsReadOnly(stamped);
	}
}
