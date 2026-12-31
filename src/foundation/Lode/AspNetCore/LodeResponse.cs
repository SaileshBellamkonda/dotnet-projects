// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Writes a value as the body of a response, in the compact form.
/// </summary>
internal static class LodeResponse
{
	/// <summary>Writes a value as text, before anything of the response is sent.</summary>
	/// <param name="value">The value.</param>
	/// <param name="type">The declared type.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <returns>The UTF-8 text.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value cannot be written.</exception>
	public static ReadOnlyMemory<byte> Text(object? value, Type type, LodeSerializerContext context)
	{
		// The context was chosen because it holds the type.
		LodeNode node = LodeSerializer.SerializeToNode(context.GetTypeInfo(type)!, value, context);
		ArrayBufferWriter<byte> output = new();
		return new CompactWriter(output, context.Options.Limits).TryWrite(node, out LodeDiagnostic? diagnostic)
			? output.WrittenMemory
			: throw new InvalidOperationException($"{diagnostic?.Code}: {diagnostic?.Message}");
	}

	/// <summary>Sends the text with the media type of Lode.</summary>
	/// <param name="context">The request.</param>
	/// <param name="body">The text.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the response is written.</returns>
	public static async Task WriteAsync(HttpContext context, ReadOnlyMemory<byte> body, CancellationToken cancellationToken = default)
	{
		context.Response.ContentType = Negotiation.MEDIA_TYPE;
		context.Response.ContentLength = body.Length;
		await context.Response.Body.WriteAsync(body, cancellationToken).ConfigureAwait(false);
	}
}
