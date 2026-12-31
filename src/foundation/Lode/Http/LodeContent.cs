// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Canonical;

namespace GoldBull.Lode.Http;

/// <summary>
/// The body of a request that holds a value as Lode, in the compact form.
/// </summary>
/// <typeparam name="T">The declared type of the value.</typeparam>
public sealed class LodeContent<T> : HttpContent
{
	private readonly ReadOnlyMemory<byte> _text;

	/// <summary>Writes the value.</summary>
	/// <param name="value">The value.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the value cannot be written.</exception>
	public LodeContent(T value, LodeSerializerContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		LodeNode node = LodeSerializer.SerializeToNode(value, context);
		ArrayBufferWriter<byte> output = new();
		if (!new CompactWriter(output, context.Options.Limits).TryWrite(node, out LodeDiagnostic? diagnostic))
		{
			throw new InvalidOperationException($"{diagnostic?.Code}: {diagnostic?.Message}");
		}

		_text = output.WrittenMemory;
		Headers.ContentType = new MediaTypeHeaderValue(LodeMediaType.NAME);
	}

	/// <inheritdoc/>
	protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
		=> SerializeToStreamAsync(stream, context, CancellationToken.None);

	/// <inheritdoc/>
	protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(stream);
		return stream.WriteAsync(_text, cancellationToken).AsTask();
	}

	/// <inheritdoc/>
	protected override bool TryComputeLength(out long length)
	{
		length = _text.Length;
		return true;
	}
}
