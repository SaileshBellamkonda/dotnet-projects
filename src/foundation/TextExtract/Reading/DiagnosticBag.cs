// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Collects the diagnostics found while a text is read and returns them in the order the specification demands.
/// </summary>
/// <remarks>
/// <para>
/// Read-time diagnostics are returned sorted by line, then column, then code. Diagnostics equal in all three keep the
/// order in which the checks found them, so the sort is stable.
/// </para>
/// </remarks>
internal sealed class DiagnosticBag
{
	private readonly List<Diagnostic> _items = [];

	/// <summary>
	/// Gets a value indicating whether an error diagnostic has been added.
	/// </summary>
	internal bool HasErrors { get; private set; }

	/// <summary>
	/// Adds a diagnostic.
	/// </summary>
	/// <param name="diagnostic">The diagnostic to add.</param>
	internal void Add(Diagnostic diagnostic)
	{
		_items.Add(diagnostic);
		if (diagnostic.Severity == DiagnosticSeverity.Error)
		{
			HasErrors = true;
		}
	}

	/// <summary>
	/// Returns the diagnostics sorted by line, then column, then code, keeping the discovery order of equal ones.
	/// </summary>
	/// <returns>A read-only list of the diagnostics.</returns>
	internal IReadOnlyList<Diagnostic> ToSortedList()
	{
		Diagnostic[] sorted = [.. _items
			.OrderBy(static diagnostic => diagnostic.Line)
			.ThenBy(static diagnostic => diagnostic.Column)
			.ThenBy(static diagnostic => diagnostic.Code, StringComparer.Ordinal)];
		return Array.AsReadOnly(sorted);
	}
}
