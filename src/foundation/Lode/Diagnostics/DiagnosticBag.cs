// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Diagnostics;

/// <summary>
/// The diagnostics of one operation, bounded by the limit on diagnostics.
/// </summary>
/// <param name="limit">The largest number of diagnostics to keep, without the one that says others were dropped.</param>
/// <param name="source">The name of the document, when known.</param>
internal sealed class DiagnosticBag(int limit, string? source)
{
	private readonly List<LodeDiagnostic> _kept = [];
	private bool _dropped;

	/// <summary>Gets a value indicating whether another warning would be kept.</summary>
	/// <value><see langword="false"/> once the limit is reached; the caller then need not build the warning.</value>
	public bool HasRoom => _kept.Count < limit;

	/// <summary>Gets the name of the document.</summary>
	/// <value>The name, or <see langword="null"/>.</value>
	public string? Source => source;

	/// <summary>Gets a value indicating whether an error was added.</summary>
	/// <value><see langword="true"/> once a diagnostic of severity error was added, kept or not.</value>
	public bool HasErrors { get; private set; }

	/// <summary>Records that a warning was found and not kept.</summary>
	public void Drop()
		=> _dropped = true;

	/// <summary>Adds a diagnostic. An error takes the place of a kept warning when the list is full.</summary>
	/// <param name="diagnostic">The diagnostic.</param>
	public void Add(LodeDiagnostic diagnostic)
	{
		HasErrors |= diagnostic.Severity == LodeDiagnosticSeverity.Error;
		if (HasRoom)
		{
			_kept.Add(diagnostic);
			return;
		}

		_dropped = true;
		if (diagnostic.Severity == LodeDiagnosticSeverity.Error)
		{
			int warning = _kept.FindLastIndex(static kept => kept.Severity != LodeDiagnosticSeverity.Error);
			if (warning >= 0)
			{
				_kept[warning] = diagnostic;
			}
		}
	}

	/// <summary>Gets the diagnostics by line, column and code, followed by the one for dropped diagnostics.</summary>
	/// <returns>A new list.</returns>
	public IReadOnlyList<LodeDiagnostic> ToList()
	{
		List<LodeDiagnostic> sorted =
		[
			.. _kept.OrderBy(static d => d.Line).ThenBy(static d => d.Column).ThenBy(static d => d.Code, StringComparer.Ordinal),
		];
		if (_dropped)
		{
			sorted.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0024, 0, 0, -1, string.Empty, source, limit.ToString(CultureInfo.InvariantCulture)));
		}

		return sorted;
	}
}
