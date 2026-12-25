// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Http.Internal;

namespace GoldBull.Http;

/// <summary>Adds the outbound address guard to an HTTP client.</summary>
public static class OutboundAddressGuardHttpClientBuilderExtensions
{
	/// <summary>Makes a client refuse blocked addresses.</summary>
	/// <param name="builder">The builder of the client.</param>
	/// <param name="options">What is permitted beyond the public addresses, and the proxy. The values are copied here.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when a proxy is named and <see cref="OutboundAddressGuardOptions.ProxyEnforcesAddressPolicy"/> is <see langword="false"/>, or its address is not an
	/// absolute <c>http</c> or <c>https</c> URI.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The primary handler of the client becomes a <see cref="SocketsHttpHandler"/> that resolves the name of the target, checks every address of it and connects to
	/// an address that it checked. It follows no redirect, keeps no cookie and uses no proxy but the named one. A handler below the others of the client refuses a
	/// target that is a blocked IP literal, <c>localhost</c> or the name of a metadata service, and keeps requests off HTTP/3.
	/// </para>
	/// <para>
	/// Other settings of the handler, such as its TLS options, may be changed with <c>ConfigurePrimaryHttpMessageHandler</c>. Creating a client fails with
	/// <see cref="InvalidOperationException"/> when its primary handler was replaced, or a setting that the guard relies on was changed.
	/// </para>
	/// <para>
	/// The guard covers the requests of this client only. It does not cover a client that a handler of this one sends with, such as the client of an OAuth2 token
	/// request, and it cannot cover a handler that answers or sends a request itself. With a proxy the proxy resolves the name of the target, so a name that
	/// resolves to a blocked address is for the proxy to refuse.
	/// </para>
	/// </remarks>
	public static IHttpClientBuilder AddOutboundAddressGuard(this IHttpClientBuilder builder, OutboundAddressGuardOptions options) =>
		AddOutboundAddressGuard(builder, options, static (host, cancellationToken) => Dns.GetHostAddressesAsync(host, cancellationToken));

	// The resolver is a parameter so that a test can name the addresses of a host.
	internal static IHttpClientBuilder AddOutboundAddressGuard(
		this IHttpClientBuilder builder,
		OutboundAddressGuardOptions options,
		Func<string, CancellationToken, Task<IPAddress[]>> resolve)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(options);

		OutboundConnector connector = new(options, resolve);
		builder.ConfigurePrimaryHttpMessageHandler(connector.CreateHandler);

		// A post configuration runs after every configuration of the client, so it sees the handler that the client really gets and its own handler comes last.
		builder.Services.PostConfigure<HttpClientFactoryOptions>(
			builder.Name,
			factory => factory.HttpMessageHandlerBuilderActions.Add(handlers =>
			{
				// With a guard for all clients and one for this client, the handler of the one that was configured last is the one in use.
				OutboundConnector inUse = OutboundConnector.Of(handlers.PrimaryHandler)
					?? throw new InvalidOperationException("The primary handler of a client with an outbound address guard was replaced or changed.");
				if (!handlers.AdditionalHandlers.OfType<OutboundTargetGuardHandler>().Any())
				{
					handlers.AdditionalHandlers.Add(new OutboundTargetGuardHandler(inUse));
				}
			}));

		return builder;
	}
}
