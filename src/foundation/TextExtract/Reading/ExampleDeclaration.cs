// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// An <c>example</c> line that the reader accepted, with the clauses that belong to it.
/// </summary>
internal sealed class ExampleDeclaration
{
	/// <summary>Gets the name of the example, as written.</summary>
	internal required string Name { get; init; }

	/// <summary>Gets the 1-based line of the <c>example</c> keyword.</summary>
	internal required int Line { get; init; }

	/// <summary>Gets the 1-based column of the <c>example</c> keyword.</summary>
	internal required int Column { get; init; }

	/// <summary>Gets the texts of the <c>input</c> lines in order.</summary>
	internal List<string> InputLines { get; } = [];

	/// <summary>Gets the <c>expect</c> lines in order.</summary>
	internal List<ExpectLine> Expectations { get; } = [];
}
