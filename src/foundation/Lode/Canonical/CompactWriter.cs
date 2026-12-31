// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Writing;

namespace GoldBull.Lode.Canonical;

/// <summary>
/// Writes data as the canonical Lode text in its compact form, as UTF-8: one line with no spaces and no line ending.
/// </summary>
/// <remarks>
/// <para>
/// It writes only what a reader with the same limits accepts, as <c>LodeWriter</c> does.
/// </para>
/// </remarks>
public sealed class CompactWriter
{
	private readonly IBufferWriter<byte> _output;
	private readonly LodeLimits _limits;
	private readonly bool _sorted;

	/// <summary>Initializes a writer.</summary>
	/// <param name="output">The buffer that receives the bytes.</param>
	/// <param name="limits">The limits of the text, or <see langword="null"/> for the defaults.</param>
	/// <param name="sorted">Whether the entries of every map are written in the order of the code points of their keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/> is <see langword="null"/>.</exception>
	public CompactWriter(IBufferWriter<byte> output, LodeLimits? limits = null, bool sorted = false)
	{
		ArgumentNullException.ThrowIfNull(output);
		_output = output;
		_limits = limits ?? new LodeLimits();
		_sorted = sorted;
	}

	/// <summary>Writes one document, without a byte order mark.</summary>
	/// <param name="document">The root value.</param>
	/// <param name="diagnostic">The reason when nothing is written.</param>
	/// <returns><see langword="true"/> when the document was written.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is <see langword="null"/>.</exception>
	public bool TryWrite(LodeNode document, out LodeDiagnostic? diagnostic)
	{
		ArgumentNullException.ThrowIfNull(document);
		CanonicalText text = new(_limits, CanonicalFormat.Compact, _sorted);
		diagnostic = text.Render(document);
		if (diagnostic is null)
		{
			_output.Write(text.Written);
		}

		return diagnostic is null;
	}
}
