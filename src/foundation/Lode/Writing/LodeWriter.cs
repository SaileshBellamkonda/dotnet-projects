// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Writing;

/// <summary>
/// Writes data as the canonical Lode text in its pretty form, as UTF-8.
/// </summary>
public sealed class LodeWriter
{
	/// <summary>Initializes a writer.</summary>
	/// <param name="output">The buffer that receives the bytes.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/> is <see langword="null"/>.</exception>
	public LodeWriter(IBufferWriter<byte> output)
	{
		throw new NotImplementedException();
	}

	/// <summary>Writes one document, without a byte order mark.</summary>
	/// <param name="document">The root value.</param>
	/// <param name="diagnostic">
	/// The reason when the value has no text: <see cref="DiagnosticCodes.GBLD0310"/>. Nothing is written then.
	/// </param>
	/// <returns><see langword="true"/> when the document was written.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is <see langword="null"/>.</exception>
	public bool TryWrite(LodeNode document, out LodeDiagnostic? diagnostic)
		=> throw new NotImplementedException();
}
