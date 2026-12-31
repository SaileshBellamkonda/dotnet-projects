// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Writing;

/// <summary>
/// Writes data as the canonical Lode text in its pretty form, as UTF-8.
/// </summary>
/// <remarks>
/// <para>
/// The writer writes only what a reader with the same limits accepts. It refuses a value that nests too deeply, holds too
/// many values, holds a text or number that is too long, or whose text is larger than a document may be, so that a
/// model in which parts are shared cannot expand without bound. No depth of the model uses the call stack.
/// </para>
/// </remarks>
public sealed class LodeWriter
{
	private readonly IBufferWriter<byte> _output;
	private readonly LodeLimits _limits;
	private readonly bool _sorted;

	/// <summary>Initializes a writer.</summary>
	/// <param name="output">The buffer that receives the bytes.</param>
	/// <param name="limits">The limits of the text, or <see langword="null"/> for the defaults.</param>
	/// <param name="sorted">Whether the entries of every map are written in the order of the code points of their keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/> is <see langword="null"/>.</exception>
	public LodeWriter(IBufferWriter<byte> output, LodeLimits? limits = null, bool sorted = false)
	{
		ArgumentNullException.ThrowIfNull(output);
		_output = output;
		_limits = limits ?? new LodeLimits();
		_sorted = sorted;
	}

	/// <summary>Writes one document, without a byte order mark.</summary>
	/// <param name="document">The root value.</param>
	/// <param name="diagnostic">
	/// The reason when nothing is written: <see cref="DiagnosticCodes.GBLD0310"/> for a string or key that has no text,
	/// or the code of the limit of <see cref="LodeLimits"/> that the text breaches.
	/// </param>
	/// <returns><see langword="true"/> when the document was written.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is <see langword="null"/>.</exception>
	public bool TryWrite(LodeNode document, out LodeDiagnostic? diagnostic)
	{
		ArgumentNullException.ThrowIfNull(document);
		CanonicalText text = new(_limits, CanonicalFormat.Pretty, _sorted);
		diagnostic = text.Render(document);
		if (diagnostic is null)
		{
			_output.Write(text.Written);
		}

		return diagnostic is null;
	}
}
