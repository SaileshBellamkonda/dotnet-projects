// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Writing;

namespace GoldBull.Lode.Interop;

/// <summary>
/// Converts Lode data to UTF-8 JSON with no spaces.
/// </summary>
/// <remarks>
/// <para>
/// A tagged value has no JSON form. Comments and directives are not data and are not written.
/// </para>
/// </remarks>
public static class LodeToJson
{
	/// <summary>Writes a value as JSON.</summary>
	/// <param name="document">The root value.</param>
	/// <param name="output">The buffer that receives the bytes.</param>
	/// <param name="diagnostic">The reason when nothing is written.</param>
	/// <param name="limits">The limits of the text, or <see langword="null"/> for the defaults.</param>
	/// <returns><see langword="true"/> when the JSON was written.</returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="document"/> or <paramref name="output"/> is <see langword="null"/>.
	/// </exception>
	public static bool TryWrite(LodeNode document, IBufferWriter<byte> output, out LodeDiagnostic? diagnostic, LodeLimits? limits = null)
	{
		ArgumentNullException.ThrowIfNull(document);
		ArgumentNullException.ThrowIfNull(output);
		CanonicalText text = new(limits ?? new LodeLimits(), CanonicalFormat.Json, sorted: false);
		diagnostic = text.Render(document);
		if (diagnostic is null)
		{
			output.Write(text.Written);
		}

		return diagnostic is null;
	}

	/// <summary>Reads a Lode document and writes its data as JSON.</summary>
	/// <param name="lode">The bytes of the Lode document.</param>
	/// <param name="output">The buffer that receives the bytes of the JSON. Nothing is written after an error.</param>
	/// <param name="options">The options of the read, or <see langword="null"/> for the defaults.</param>
	/// <returns>The diagnostics of the read and of the conversion, with the positions in the document.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">
	/// Thrown when the profile of the options is <see cref="LodeProfile.Full"/> and the document uses a construct of that
	/// profile, which is not read yet.
	/// </exception>
	public static IReadOnlyList<LodeDiagnostic> Convert(ReadOnlySpan<byte> lode, IBufferWriter<byte> output, LodeReaderOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(output);
		Utf8LodeReader reader = new(lode, options) { RecordTags = true };
		LodeReadResult result = reader.ReadDocument();
		if (result.Document is null)
		{
			return result.Diagnostics;
		}

		LodeLimits limits = options?.Limits ?? new LodeLimits();
		CanonicalText text = new(limits, CanonicalFormat.Json, sorted: false);
		LodeDiagnostic? failure = text.Render(result.Document);
		if (failure is not { } diagnostic)
		{
			output.Write(text.Written);
			return result.Diagnostics;
		}

		if (text.Refused is not null && reader.TagPositions.TryGetValue(text.Refused, out TextPosition at))
		{
			diagnostic = diagnostic with { Line = at.Line, Column = at.Column, ByteOffset = at.Offset, Excerpt = Lexer.Excerpt(lode, at.Offset) };
		}

		DiagnosticBag bag = new(limits.MaxDiagnostics, options?.SourceName);
		foreach (LodeDiagnostic warning in result.Diagnostics)
		{
			bag.Add(warning);
		}

		bag.Add(diagnostic with { Source = options?.SourceName });
		return bag.ToList();
	}
}
