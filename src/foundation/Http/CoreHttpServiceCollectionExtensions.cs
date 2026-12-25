// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http.Handlers;
using GoldBull.Http.Internal;
using GoldBull.Http.Options;
using GoldBull.Http.Options.Validators;

namespace GoldBull.Http;

/// <summary>
/// Extension methods for registering HTTP clients with OAuth2 authentication.
/// </summary>
/// <remarks>
/// Provides methods to configure <see cref="IHttpClientFactory"/> with <see cref="OAuth2TokenHandler"/> for automatic token management.
/// Supports both default and named/keyed registrations for multi-tenant scenarios.
/// </remarks>
/// <example>
/// <code>
/// services.AddHttpClient(&quot;MyApiClient&quot;)
///     .AddOAuth2TokenHandler(&quot;OAuth2:Client&quot;, validateOptionsOnStart: true);
/// </code>
/// </example>
/// <seealso cref="IHttpClientFactory"/>
/// <seealso cref="OAuth2TokenHandler"/>
/// <seealso cref="OAuth2ClientOptions"/>
public static class CoreHttpServiceCollectionExtensions
{
	/// <summary>
	/// Adds an <see cref="OAuth2TokenHandler"/> to the HTTP client pipeline with configuration binding and validation.
	/// </summary>
	/// <param name="httpClientBuilder">The <see cref="IHttpClientBuilder"/> to configure.</param>
	/// <param name="configurationSectionName">The configuration section name for <see cref="OAuth2ClientOptions"/>.</param>
	/// <param name="serviceKey">Optional service key for named registrations.</param>
	/// <param name="validateOptionsOnStart">If <see langword="true"/>, validates options at startup.</param>
	/// <returns>The <see cref="IHttpClientBuilder"/> for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="httpClientBuilder"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown if a registration without a key, or with the same <paramref name="serviceKey"/>, is already present for a different
	/// <paramref name="configurationSectionName"/>: each of them binds one options instance, so the second section needs a key of its own.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Registers <see cref="OAuth2ClientOptionsValidator"/>, binds configuration, and adds <see cref="OAuth2TokenHandler"/> to the message pipeline.
	/// Supports both default and keyed service registrations for multi-tenant scenarios.
	/// </para>
	/// <para>
	/// The given client and the client that sends token requests are given <see cref="UseCredentialSafeLogging"/>, once each: a repeated call
	/// leaves a host's <c>AddDefaultLogger()</c> in place. Without <see cref="OAuth2ClientOptions.HttpClientName"/> the token request goes through
	/// the client named <see cref="OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME"/>, which this method registers, and no longer through the
	/// unnamed client: proxy or certificate settings of the unnamed client do not apply to it. A token client named in
	/// <see cref="OAuth2ClientOptions.HttpClientName"/> is known only at run time, so it needs <c>UseCredentialSafeLogging()</c> from the host.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Default registration
	/// services.AddHttpClient(&quot;ApiClient&quot;)
	///     .AddOAuth2TokenHandler(&quot;OAuth2:Client&quot;, validateOptionsOnStart: true);
	///
	/// // Named/keyed registration for multi-tenant
	/// services.AddHttpClient(&quot;TenantClient&quot;)
	///     .AddOAuth2TokenHandler(&quot;OAuth2:TenantClient&quot;, &quot;tenant1&quot;, validateOptionsOnStart: true);
	/// </code>
	/// </example>
	/// <seealso cref="OAuth2TokenHandler"/>
	/// <seealso cref="OAuth2ClientOptions"/>
	/// <seealso cref="OAuth2ClientOptionsValidator"/>
	public static IHttpClientBuilder AddOAuth2TokenHandler(this IHttpClientBuilder httpClientBuilder,
		string configurationSectionName,
		string? serviceKey = null,
		bool validateOptionsOnStart = false)
	{
		// Validate if httpClientBuilder is null
		ArgumentNullException.ThrowIfNull(httpClientBuilder);

		// The handler gets its tokens from the provider, which outlives the handler chains that the factory replaces
		_ = httpClientBuilder.Services.AddOAuth2AccessTokenProvider();

		// Register options validator for OAuth2ClientOptions using TryAddEnumerable for proper registration
		httpClientBuilder.Services.TryAddEnumerable(
			ServiceDescriptor.Singleton<IValidateOptions<OAuth2ClientOptions>, OAuth2ClientOptionsValidator>()
		);

		ClaimOptions(httpClientBuilder.Services, string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey, configurationSectionName);

		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			// Register options binding for default (unnamed) options with validation on start
			OptionsBuilder<OAuth2ClientOptions> oauthClient2OptionsBuilder = httpClientBuilder.Services.AddOptions<OAuth2ClientOptions>()
				.BindConfiguration(configurationSectionName);

			if (validateOptionsOnStart)
			{
				oauthClient2OptionsBuilder.ValidateOnStart();
			}

			// Register the OAuth2TokenHandler as transient for default usage
			httpClientBuilder.Services.TryAddTransient((provider) =>
			{
				// Resolve named options for the serviceKey using IOptions
				OAuth2ClientOptions options = provider.GetRequiredService<IOptions<OAuth2ClientOptions>>().Value;

				// Create and return a new OAuth2TokenHandler instance
				return new OAuth2TokenHandler(options, provider.GetRequiredService<IOAuth2AccessTokenProvider>(), $"handler:{EscapeKeyPart(configurationSectionName)}");
			});

			// Configure HttpClientFactoryOptions to add the handler to the pipeline
			httpClientBuilder.Services.Configure<HttpClientFactoryOptions>(httpClientBuilder.Name,
				options => options.HttpMessageHandlerBuilderActions.Add(b => b.AdditionalHandlers.Add(b.Services.GetRequiredService<OAuth2TokenHandler>()))
			);
		}
		else
		{
			// Register options binding for named options using serviceKey with validation on start
			OptionsBuilder<OAuth2ClientOptions> oauthClient2OptionsBuilder = httpClientBuilder.Services.AddOptions<OAuth2ClientOptions>(serviceKey)
				.BindConfiguration(configurationSectionName);

			if (validateOptionsOnStart)
			{
				oauthClient2OptionsBuilder.ValidateOnStart();
			}

			// Register a keyed transient handler for the given serviceKey
			httpClientBuilder.Services.TryAddKeyedTransient(serviceKey, (provider, _) =>
			{
				// Resolve named options for the serviceKey using IOptionsMonitor
				OAuth2ClientOptions options = provider.GetRequiredService<IOptionsMonitor<OAuth2ClientOptions>>().Get(serviceKey);

				// Create and return a new OAuth2TokenHandler instance
				return new OAuth2TokenHandler(
					options, provider.GetRequiredService<IOAuth2AccessTokenProvider>(), $"handler:{EscapeKeyPart(configurationSectionName)}/{EscapeKeyPart(serviceKey)}");
			});

			// Configure HttpClientFactoryOptions to add the keyed handler to the pipeline
			httpClientBuilder.Services.Configure<HttpClientFactoryOptions>(httpClientBuilder.Name,
				options => options.HttpMessageHandlerBuilderActions.Add(b => b.AdditionalHandlers.Add(b.Services.GetRequiredKeyedService<OAuth2TokenHandler>(serviceKey)))
			);
		}

		// The factory's default loggers write header values (the bearer token, the Basic credentials) into their records: the API client logs
		// safely, as the dedicated token client does, each once, so a repeated call does not undo a host's opt-out
		ApplySafeLoggingOnce(httpClientBuilder);

		// Return the builder for chaining additional configuration
		return httpClientBuilder;
	}

	/// <summary>
	/// Adds the <see cref="IOAuth2AccessTokenProvider"/> and, unless the host registered an <see cref="IOAuth2TokenStore"/>, a store that keeps the
	/// tokens in memory.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
	/// <returns>The same <see cref="IServiceCollection"/> for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <see cref="AddOAuth2TokenHandler"/> calls this. The client named <see cref="OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME"/>, which sends the token
	/// requests of options without a client name, is added with <see cref="UseCredentialSafeLogging"/> and follows no redirect. A
	/// <see cref="TimeProvider"/> registered in the container decides when a token expires and when a token request has run too long.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddOAuth2AccessTokenProvider(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddSingleton<IOAuth2TokenStore>(static _ => new InMemoryOAuth2TokenStore());
		services.TryAddSingleton<IOAuth2AccessTokenProvider>(static provider => new OAuth2AccessTokenProvider(
			provider.GetRequiredService<IOAuth2TokenStore>(),
			provider.GetRequiredService<IHttpClientFactory>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System));
		ApplySafeLoggingOnce(services.AddHttpClient(OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME));
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<HttpClientFactoryOptions>, TokenClientRedirectRefusal>());

		return services;
	}

	// Each serviceKey, and the unkeyed registration, binds one options instance, so a second section would overwrite what the first one set
	private static void ClaimOptions(IServiceCollection services, string? serviceKey, string sectionName)
	{
		OAuth2Section? existing = services
			.Where(descriptor => descriptor.ServiceType == typeof(OAuth2Section))
			.Select(descriptor => (OAuth2Section?)descriptor.ImplementationInstance)
			.FirstOrDefault(section => string.Equals(section?.ServiceKey, serviceKey, StringComparison.Ordinal));

		if (existing is null)
		{
			services.AddSingleton(new OAuth2Section(serviceKey, sectionName));
		}
		else if (!string.Equals(existing.Name, sectionName, StringComparison.Ordinal))
		{
			throw new InvalidOperationException(serviceKey is null
				? $"An unkeyed OAuth2 token handler is already registered for the configuration section '{existing.Name}'; give '{sectionName}' its own serviceKey."
				: $"An OAuth2 token handler with the serviceKey '{serviceKey}' is already registered for the configuration section '{existing.Name}'; give '{sectionName}' another serviceKey.");
		}
	}

	// '/' stands between the section and the serviceKey in a store key, so neither keeps one as it is
	private static string EscapeKeyPart(string part) => part.Replace("%", "%25", StringComparison.Ordinal).Replace("/", "%2F", StringComparison.Ordinal);

	/// <summary>Applies <see cref="UseCredentialSafeLogging"/> to a client the first time its name is registered through this library.</summary>
	/// <param name="builder">The builder of the client.</param>
	internal static void ApplySafeLoggingOnce(IHttpClientBuilder builder)
	{
		bool applied = builder.Services.Any(descriptor => descriptor.ServiceType == typeof(SafeLoggingMarker)
			&& string.Equals(((SafeLoggingMarker?)descriptor.ImplementationInstance)?.ClientName, builder.Name, StringComparison.Ordinal));
		if (applied)
		{
			return;
		}

		builder.Services.AddSingleton(new SafeLoggingMarker(builder.Name));
		_ = builder.UseCredentialSafeLogging();
	}

	/// <summary>
	/// Replaces the loggers <see cref="IHttpClientFactory"/> adds to a client by one that writes only the method, the address, the status
	/// and the elapsed time of each request.
	/// </summary>
	/// <param name="builder">The <see cref="IHttpClientBuilder"/> of the client to configure.</param>
	/// <param name="includePath">
	/// <see langword="true"/> to write the path of the address as well; <see langword="false"/> to write the scheme, host and port only.
	/// </param>
	/// <returns>The <see cref="IHttpClientBuilder"/> for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The default loggers of the factory keep header values in the structured state of their records (at <see cref="LogLevel.Trace"/>)
	/// and write the path, so a sink that reads the state, such as Serilog or OpenTelemetry, receives a bearer token or an API key.
	/// The replacement never writes a header, the query string, the user info of the address, a body or the message of an exception;
	/// a failure is reported by the type of its exception only. Pass <see langword="false"/> for <paramref name="includePath"/> when a
	/// secret can sit in the path.
	/// </para>
	/// <para>
	/// Records use the category <c>System.Net.Http.HttpClient.{name}.Request</c>, so a host filter on <c>System.Net.Http.HttpClient</c>
	/// still applies. The call removes every logger registered for the client so far, those a host added through
	/// <c>ConfigureHttpClientDefaults</c> included; a logger or <c>AddDefaultLogger()</c> registered after this call stays, which is how a
	/// host opts back in to the default records and accepts what they hold.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddHttpClient(&quot;MyApiClient&quot;)
	///     .UseCredentialSafeLogging();
	/// </code>
	/// </example>
	/// <seealso cref="IHttpClientFactory"/>
	public static IHttpClientBuilder UseCredentialSafeLogging(this IHttpClientBuilder builder, bool includePath = true)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The name is null when the builder comes from ConfigureHttpClientDefaults; the prefix keeps the host's category filters working
		string category = $"System.Net.Http.HttpClient.{builder.Name ?? "Default"}.Request";

		return builder
			.RemoveAllLoggers()
			.AddLogger(provider => new CredentialSafeHttpClientLogger(provider.GetRequiredService<ILoggerFactory>().CreateLogger(category), includePath));
	}

	/// <summary>Remembers that <see cref="ApplySafeLoggingOnce"/> already applied the safe logging to a client.</summary>
	/// <param name="ClientName">The name of the HTTP client.</param>
	private sealed record SafeLoggingMarker(string ClientName);

	/// <summary>Remembers the configuration section an OAuth2 registration was bound to.</summary>
	/// <param name="ServiceKey">The key of the registration, or <see langword="null"/> for the unkeyed one.</param>
	/// <param name="Name">The configuration section name.</param>
	private sealed record OAuth2Section(string? ServiceKey, string Name);

	// A redirect that keeps the method would send the form, and the secrets in it, to whatever address the answer names. It runs after every
	// configuration of the client, so a primary handler that the host set is covered too.
	private sealed class TokenClientRedirectRefusal : IPostConfigureOptions<HttpClientFactoryOptions>
	{
		public void PostConfigure(string? name, HttpClientFactoryOptions options)
		{
			if (string.Equals(name, OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME, StringComparison.Ordinal))
			{
				options.HttpMessageHandlerBuilderActions.Add(static builder => FollowNoRedirect(builder.PrimaryHandler));
			}
		}

		private static void FollowNoRedirect(HttpMessageHandler handler)
		{
			while (handler is DelegatingHandler { InnerHandler: { } inner })
			{
				handler = inner;
			}

			// Written only when it has to change: a handler that has already sent refuses every write
			if (handler is SocketsHttpHandler { AllowAutoRedirect: true } sockets)
			{
				sockets.AllowAutoRedirect = false;
			}
			else if (handler is HttpClientHandler { AllowAutoRedirect: true } client)
			{
				client.AllowAutoRedirect = false;
			}
		}
	}
}
