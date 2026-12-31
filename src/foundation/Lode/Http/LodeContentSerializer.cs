// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Http;

/// <summary>
/// Makes Refit send and receive Lode.
/// </summary>
/// <remarks>
/// A response is read as <see cref="HttpClientLodeExtensions.ReadFromLodeAsync{T}"/> reads it.
/// </remarks>
/// <param name="context">The context that holds the metadata of the types sent and received.</param>
public sealed class LodeContentSerializer(LodeSerializerContext context) : IHttpContentSerializer
{
	/// <inheritdoc/>
	public HttpContent ToHttpContent<T>(T item)
		=> new LodeContent<T>(item, context);

	/// <inheritdoc/>
	public Task<T?> FromHttpContentAsync<T>(HttpContent content, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(content);
		return ReadAsync(content, context, cancellationToken);

		static async Task<T?> ReadAsync(HttpContent content, LodeSerializerContext context, CancellationToken cancellationToken)
			=> (await LodeResponseReader.ReadAsync<T>(content, null, context, cancellationToken).ConfigureAwait(false)).Value;
	}
}
