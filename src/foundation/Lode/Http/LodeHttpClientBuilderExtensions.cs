// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Http;

/// <summary>
/// Registers clients that speak Lode.
/// </summary>
public static class LodeHttpClientBuilderExtensions
{
	/// <summary>Registers a named client that accepts Lode and logs no credential.</summary>
	/// <param name="services">The services.</param>
	/// <param name="name">The name of the client.</param>
	/// <param name="context">The context whose size limit bounds what the client buffers.</param>
	/// <param name="configure">Configures the client.</param>
	/// <returns>The builder of the client.</returns>
	public static IHttpClientBuilder AddLodeHttpClient(this IServiceCollection services, string name, LodeSerializerContext context, Action<HttpClient>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(context);
		int most = (context.Options.Limits ?? new LodeLimits()).MaxDocumentBytes;
		return services
			.AddHttpClient(name, client =>
			{
				// A name registered twice runs both configurations on one client.
				MediaTypeWithQualityHeaderValue accept = new(LodeMediaType.NAME);
				if (!client.DefaultRequestHeaders.Accept.Contains(accept))
				{
					client.DefaultRequestHeaders.Accept.Add(accept);
				}

				// Bounds the responses that a caller has the client buffer.
				client.MaxResponseContentBufferSize = most;
				configure?.Invoke(client);
			})
			.UseCredentialSafeLogging();
	}
}
