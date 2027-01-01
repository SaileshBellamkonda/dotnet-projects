// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Testing;

/// <summary>
/// What a read returned, with the header of the reader.
/// </summary>
/// <param name="Result">The data and the diagnostics.</param>
/// <param name="Version">The version of the document.</param>
/// <param name="Profile">The profile of the document.</param>
/// <param name="SchemaReference">The schema that the document names.</param>
/// <param name="SchemaPin">The pin of that schema.</param>
internal sealed record LodeReadOutcome(LodeReadResult Result, Version? Version, LodeProfile Profile, string? SchemaReference, string? SchemaPin)
{
	/// <summary>Gets the diagnostics.</summary>
	/// <value>The diagnostics of the read.</value>
	public IReadOnlyList<LodeDiagnostic> Diagnostics => Result.Diagnostics;

	/// <summary>Asserts a read without diagnostics and returns its data.</summary>
	/// <returns>The root value.</returns>
	public LodeNode AssertRead()
	{
		Assert.Empty(Result.Diagnostics);
		return Assert.IsType<LodeNode>(Result.Document, exactMatch: false);
	}

	/// <summary>Asserts a read without diagnostics whose data has the notation of <see cref="LodeNotation"/>.</summary>
	/// <param name="expected">The notation.</param>
	public void AssertData(string expected)
		=> Assert.Equal(expected, LodeNotation.Of(AssertRead()));

	/// <summary>Asserts a failed read with exactly one diagnostic and returns it.</summary>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>The diagnostic.</returns>
	public LodeDiagnostic AssertError(string code, int line, int column)
	{
		Assert.Null(Result.Document);
		LodeDiagnostic diagnostic = Assert.Single(Result.Diagnostics);
		Assert.Equal((code, line, column), (diagnostic.Code, diagnostic.Line, diagnostic.Column));
		Assert.Equal(LodeDiagnosticSeverity.Error, diagnostic.Severity);
		return diagnostic;
	}

	/// <summary>Asserts the codes and positions of all diagnostics, in order.</summary>
	/// <param name="expected">The expected diagnostics.</param>
	public void AssertDiagnostics(params (string Code, int Line, int Column)[] expected)
		=> Assert.Equal(expected, Result.Diagnostics.Select(d => (d.Code, d.Line, d.Column)).ToArray());
}
