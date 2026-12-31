// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Http;

/// <summary>
/// Makes clients speak Lode.
/// </summary>
public static class LodeHttpClientBuilderExtensions
{
	/// <summary>Makes a client accept Lode, bounds what it buffers and keeps credentials out of its log.</summary>
	/// <remarks>
	/// <para>
	/// Give a <see cref="LodeContentSerializer"/> of the same client the same context. The context here bounds what the
	/// client buffers, and that of the serializer what is read. When their limits differ, a buffered response has to fit
	/// both, and one above the limit here fails with an <see cref="HttpRequestException"/> before the serializer reads it.
	/// </para>
	/// </remarks>
	/// <param name="builder">The builder of the client.</param>
	/// <param name="context">The context whose size limit bounds what the client buffers.</param>
	/// <returns>The <paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static IHttpClientBuilder AddLode(this IHttpClientBuilder builder, LodeSerializerContext context)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(context);
		int most = (context.Options.Limits ?? new LodeLimits()).MaxDocumentBytes;
		return builder
			.ConfigureHttpClient(client =>
			{
				// Added twice, both configurations run on one client.
				MediaTypeWithQualityHeaderValue accept = new(LodeMediaType.NAME);
				if (!client.DefaultRequestHeaders.Accept.Contains(accept))
				{
					client.DefaultRequestHeaders.Accept.Add(accept);
				}

				// Bounds the responses that a caller has the client buffer.
				client.MaxResponseContentBufferSize = most;
			})
			.UseCredentialSafeLogging();
	}
}
