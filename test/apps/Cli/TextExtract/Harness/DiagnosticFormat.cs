// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Harness.ExtractionSupport;

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// Renders diagnostics in the form <c>CODE line:column</c> followed by <c>(Source X)</c> when the diagnostic names a source
/// (<c>(Source "")</c> for the empty text), so that whole lists can be compared in the tests of the importer.
/// </summary>
internal static class DiagnosticFormat
{
	/// <summary>Renders one diagnostic.</summary>
	/// <param name="diagnostic">The diagnostic.</param>
	/// <returns>The text, for example <c>TX2002 0:0 (Source second)</c>.</returns>
	internal static string Render(Diagnostic diagnostic)
	{
		string text = diagnostic.Code + " " + Inv(diagnostic.Line) + ":" + Inv(diagnostic.Column);
		if (diagnostic.Source is not null)
		{
			text += " (Source " + (diagnostic.Source.Length == 0 ? "\"\"" : diagnostic.Source) + ")";
		}

		return text;
	}

	/// <summary>Renders a list of diagnostics in the order given.</summary>
	/// <param name="diagnostics">The diagnostics.</param>
	/// <returns>The rendered diagnostics.</returns>
	internal static string[] Render(IEnumerable<Diagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);
		return [.. diagnostics.Select(Render)];
	}

	/// <summary>Describes a list of diagnostics for the message of a failed assertion.</summary>
	/// <param name="diagnostics">The diagnostics.</param>
	/// <returns>The <see cref="Diagnostic.ToString"/> texts, separated by semicolons.</returns>
	internal static string Describe(IEnumerable<Diagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);
		return string.Join("; ", diagnostics.Select(static diagnostic => diagnostic.ToString()));
	}
}
