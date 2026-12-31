// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Interop;

/// <summary>
/// Converts I-JSON (RFC 7493) to Lode data.
/// </summary>
/// <remarks>
/// <para>
/// No type is guessed from a string, and no digit of a number is lost.
/// </para>
/// </remarks>
public static class JsonToLode
{
	/// <summary>Reads one JSON text.</summary>
	/// <param name="utf8">The bytes of the JSON text.</param>
	/// <param name="limits">The limits of the read, or <see langword="null"/> for the defaults.</param>
	/// <param name="sourceName">The name of the input in diagnostics, or <see langword="null"/>.</param>
	/// <returns>The data and the diagnostics; no data after an error.</returns>
	public static LodeReadResult Read(ReadOnlySpan<byte> utf8, LodeLimits? limits = null, string? sourceName = null)
	{
		LodeLimits used = limits ?? new LodeLimits();
		DiagnosticBag diagnostics = new(used.MaxDiagnostics, sourceName);
		if (utf8.Length > used.MaxDocumentBytes)
		{
			string largest = DiagnosticFactory.Text(used.MaxDocumentBytes);
			diagnostics.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0010, 0, 0, -1, string.Empty, sourceName, largest));
			return new LodeReadResult(null, diagnostics.ToList());
		}

		JsonParser parser = new(utf8, used, diagnostics);
		LodeNode? document = parser.Parse();
		return new LodeReadResult(document, diagnostics.ToList());
	}
}
