// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// The outcome of reading one document.
/// </summary>
public sealed class LodeReadResult
{
	/// <summary>Initializes an outcome.</summary>
	/// <param name="document">The data, or <see langword="null"/> when the read failed.</param>
	/// <param name="diagnostics">The diagnostics, in order.</param>
	internal LodeReadResult(LodeNode? document, IReadOnlyList<LodeDiagnostic> diagnostics)
	{
		Document = document;
		Diagnostics = diagnostics;
	}

	/// <summary>Gets the data of the document.</summary>
	/// <value>The root value, or <see langword="null"/> when the read found an error.</value>
	public LodeNode? Document { get; }

	/// <summary>Gets the diagnostics of the read.</summary>
	/// <value>Errors and warnings, sorted by position; empty when there are none.</value>
	public IReadOnlyList<LodeDiagnostic> Diagnostics { get; }
}
