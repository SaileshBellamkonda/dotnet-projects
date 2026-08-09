// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Browser;
using GoldBull.Ui.Clients;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui;

/// <summary>
/// Registers clients for the APIs that the user interface calls on behalf of the signed-in user.
/// </summary>
/// <remarks>
/// <para>
/// The handlers of <c>IHttpClientFactory</c> live in a dependency injection scope of their own, so a handler added to a
/// named client cannot tell which user, or which Blazor Server circuit, a request belongs to. The clients registered
/// here are therefore built in the caller's scope: a handler that asks that scope's <see cref="IApiCredentialProvider"/>
/// is put around the pooled pipeline that <see cref="IHttpMessageHandlerFactory"/> keeps.
/// </para>
/// </remarks>
public static class UiApiClientServiceCollectionExtensions
{
	private static readonly TimeSpan _pooledConnectionLifetime = TimeSpan.FromMinutes(2);

	/// <summary>
	/// Adds a client of a downstream API, built once per scope with that scope's credential.
	/// </summary>
	/// <typeparam name="TClient">The type of the client, such as a generated REST interface.</typeparam>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="api">The API the client calls. Several clients may share one API when they describe it the same way.</param>
	/// <param name="factory">Builds the client over the <see cref="HttpClient"/> of the scope.</param>
	/// <returns>The builder of the named client <see cref="UiDownstreamApi.Name"/>, for adding handlers or replacing the primary one.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/>, <paramref name="api"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Another registration already uses the name of <paramref name="api"/> for a different description. Resolving the
	/// client throws the same type when no base address is configured for the API.
	/// </exception>
	/// <remarks>
	/// <para>
	/// <typeparamref name="TClient"/> is registered as scoped. Resolving it needs an <see cref="IApiCredentialProvider"/>.
	/// </para>
	/// <para>
	/// The credential is attached only to requests below the base address of the client, which gets a trailing slash if it
	/// has none. When the provider answers that the user has to sign in again, the request is not sent and the client
	/// receives a <c>401 Unauthorized</c> response. Such a refusal, and a <c>401</c> from the API, are reported to the
	/// scope's <see cref="UiSessionState"/>. Only asynchronous sending is supported.
	/// </para>
	/// <para>
	/// The base address is <see cref="UiDownstreamApi.ServerBaseAddress"/> unless a later
	/// <c>ConfigureHttpClient</c> call on the named client sets another. In a browser that added
	/// <c>AddUiBrowserSignIn</c>, the base address is the host's forwarder instead. Outside the browser the primary handler follows no
	/// redirects and keeps no cookies, so that neither the credential nor a cookie reaches another user or host, and it
	/// renews its pooled connections periodically, because a client may live as long as a circuit does.
	/// </para>
	/// <para>
	/// Handlers added through the returned builder run in the factory's own scope, below the credential handler.
	/// </para>
	/// <para>
	/// The named client logs through <see cref="GoldBull.Http.CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging"/>: one record per request with its method, address
	/// (query and user info left out), status and elapsed time, and never a header, so the user's token is in no record. That is applied by the first
	/// registration of an API only, so a host's <c>AddDefaultLogger()</c> on the returned builder, which restores the default records and their
	/// risk, survives a second client of the same API.
	/// </para>
	/// </remarks>
	public static IHttpClientBuilder AddUiApiClient<TClient>(
		this IServiceCollection services,
		UiDownstreamApi api,
		Func<HttpClient, IServiceProvider, TClient> factory)
		where TClient : class
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(api);
		ArgumentNullException.ThrowIfNull(factory);

		UiDownstreamApi? registered = services
			.Where(static descriptor => !descriptor.IsKeyedService)
			.Select(static descriptor => descriptor.ImplementationInstance)
			.OfType<UiDownstreamApi>()
			.FirstOrDefault(candidate => string.Equals(candidate.Name, api.Name, StringComparison.OrdinalIgnoreCase));

		if (registered is not null && !DescribesTheSame(registered, api))
		{
			throw new InvalidOperationException($"The UI API '{api.Name}' is already registered with another description.");
		}

		UiApiClientKey key = new(api.Name);
		IHttpClientBuilder builder = services.AddHttpClient(api.Name);
		services.TryAddScoped<UiSessionState>();

		if (registered is null)
		{
			services.AddSingleton(api);
			Configure(builder, api);

			// The factory's default loggers write header values, the user's bearer token among them, into their records
			_ = builder.UseCredentialSafeLogging();
			services.AddKeyedScoped<HttpClient>(key, (provider, _) => CreateScopedClient(provider, api));
		}

		services.AddScoped(provider => factory(provider.GetRequiredKeyedService<HttpClient>(key), provider));

		return builder;
	}

	private static bool DescribesTheSame(UiDownstreamApi first, UiDownstreamApi second)
		=> string.Equals(first.Name, second.Name, StringComparison.Ordinal)
			&& first.ServerBaseAddress == second.ServerBaseAddress
			&& string.Equals(first.Resource, second.Resource, StringComparison.Ordinal)
			&& first.Scopes.SequenceEqual(second.Scopes, StringComparer.Ordinal);

	private static void Configure(IHttpClientBuilder builder, UiDownstreamApi api)
	{
		if (api.ServerBaseAddress is { } address)
		{
			builder.ConfigureHttpClient(client => client.BaseAddress = address);
		}

		// The browser brings its own handler, which pools connections and follows redirects the browser's way.
		if (!OperatingSystem.IsBrowser())
		{
			// The connections are renewed by the handler itself, so the factory keeps one pipeline for every scope.
			builder
				.UseSocketsHttpHandler(static (handler, _) =>
				{
					handler.AllowAutoRedirect = false;
					handler.UseCookies = false;
					handler.PooledConnectionLifetime = _pooledConnectionLifetime;
				})
				.SetHandlerLifetime(Timeout.InfiniteTimeSpan);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The client keeps the handler for the life of the scope. Neither owns anything to release: the connections belong to the factory's pipeline.")]
	private static HttpClient CreateScopedClient(IServiceProvider provider, UiDownstreamApi api)
	{
		IApiCredentialProvider credentials = provider.GetRequiredService<IApiCredentialProvider>();
		HttpClientFactoryOptions options = provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(api.Name);

		ApiCredentialHandler handler = new(api, credentials, provider.GetService<UiSessionState>())
		{
			InnerHandler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(api.Name),
		};
		HttpClient client = new(handler, disposeHandler: false);

		foreach (Action<HttpClient> configure in options.HttpClientActions)
		{
			configure(client);
		}

		// A browser calls its host, which forwards the call with the user's token.
		if (provider.GetService<UiForwarderAddresses>() is { } forwarder)
		{
			client.BaseAddress = forwarder.GetBaseAddress(api);
		}

		if (client.BaseAddress is not { IsAbsoluteUri: true } baseAddress)
		{
			client.Dispose();

			throw new InvalidOperationException(
				$"The UI API '{api.Name}' has no base address. Set {nameof(UiDownstreamApi.ServerBaseAddress)} where the API is called directly.");
		}

		// With a trailing slash, "below the base address" means the same to this handler and to HttpClient.
		if (!baseAddress.AbsolutePath.EndsWith('/'))
		{
			baseAddress = new Uri(baseAddress.GetLeftPart(UriPartial.Path) + "/");
			client.BaseAddress = baseAddress;
		}

		handler.BaseAddress = baseAddress;

		return client;
	}
}
