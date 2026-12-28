// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Steps.Http.Internal;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Extension methods for registering JSON HTTP steps in Workflow.
/// </summary>
/// <remarks>
/// <para>
/// This static class extends <see cref="IWorkflowWorkerBuilder"/> to enable seamless integration of HTTP-based steps
/// into workflows. It abstracts the complexity of HTTP client setup, step registration, and dependency injection.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>Discovers and registers all <see cref="IJsonHttpSteps"/> implementations for use in workflows</item>
///   <item>Supports multiple keyed HTTP client configurations for different APIs or endpoints</item>
///   <item>Integrates with Refit for strongly-typed HTTP client generation and serialization</item>
///   <item>Allows flexible naming and configuration of HTTP clients via DI</item>
///   <item>Handles step registration through reflection and attribute discovery</item>
///   <item>Ensures proper lifetime and resource management for HTTP clients and steps</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="number">
///   <item>Registering default or custom HTTP steps for workflows</item>
///   <item>Supporting multiple external APIs with distinct configurations</item>
///   <item>Enabling advanced serialization and error handling for HTTP steps</item>
/// </list>
/// </para>
/// <para>
/// Integration notes:
/// <list type="bullet">
///   <item>Relies on <see cref="IServiceCollection"/> for DI and service registration</item>
///   <item>Requires Refit and System.Text.Json for serialization</item>
///   <item>Steps must be annotated for automatic discovery</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Register JSON HTTP steps with default configuration
/// builder.AddJsonHttpSteps(&quot;api-client&quot;);
///
/// // Register with custom HTTP client and settings
/// builder.AddJsonHttpSteps(&quot;api-client&quot;,
///     httpClientName: &quot;external-api&quot;,
///     settings: RefitSettings.ForJsonContext(OrderJsonContext.Default)); // a source-generated context of your own
/// </code>
/// </example>
/// <seealso cref="IWorkflowWorkerBuilder"/>
/// <seealso cref="IJsonHttpSteps"/>
/// <seealso cref="RefitSettings"/>
public static class WorkflowStepsHttpWorkerBuilderExtensions
{
	/// <summary>
	/// Registers <see cref="IJsonHttpSteps"/> implementations with the dependency injection container and configures annotated steps for the workflow worker.
	/// Enables HTTP-based steps in workflows with proper service registration and client configuration.
	/// </summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure with JSON HTTP steps.</param>
	/// <param name="serviceKey">
	/// The service key for keyed service registration, enabling multiple HTTP client configurations in the same application.
	/// Used to distinguish between different API clients or service endpoints.
	/// </param>
	/// <param name="jsonHttpClientServiceKey">
	/// Optional service key for the underlying HTTP client registration. If not provided, defaults to <paramref name="serviceKey"/>.
	/// Allows separation of HTTP client configuration from step service registration.
	/// </param>
	/// <param name="httpClientName">
	/// Optional named HTTP client configuration to use. If not provided, uses the default HTTP client configuration.
	/// References a named client registered with <see cref="HttpClientFactoryServiceCollectionExtensions.AddHttpClient(IServiceCollection, string)"/>.
	/// </param>
	/// <param name="settings">
	/// Optional <see cref="RefitSettings"/> for customizing HTTP client behavior, serialization, and error handling.
	/// If not provided, the client serializes with System.Text.Json: camel case names, enums as camel case text, and reflection for the host's own types.
	/// Settings that are passed are used as they are.
	/// </param>
	/// <returns>
	/// The configured <see cref="IWorkflowWorkerBuilder"/> with JSON HTTP steps, annotated steps, and HTTP client registrations.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="serviceKey"/> is <see langword="null"/> or whitespace.</exception>
	/// <remarks>
	/// This method performs the following registrations:
	/// <list type="number">
	/// <item>Registers a generic JSON HTTP client with the specified service key</item>
	/// <item>Adds the JMESPath engine that evaluates the path expression of a request, with the functions the host registers</item>
	/// <item>Registers <see cref="IJsonHttpSteps"/> as a keyed transient service</item>
	/// <item>Discovers and registers all steps with Workflow attribute annotations</item>
	/// <item>Configures proper service lifetime management for HTTP resources</item>
	/// </list>
	/// <para>
	/// The registered steps can be used in workflows to make HTTP calls with automatic
	/// serialization, error handling, and retry logic.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Basic registration
	/// builder.AddJsonHttpSteps(&quot;external-api&quot;);
	///
	/// // Advanced configuration with custom settings
	/// RefitSettings refitSettings = RefitSettings.ForJsonContext(OrderJsonContext.Default);
	/// refitSettings.ExceptionFactory = (msg) => Task.FromResult&lt;Exception&gt;(new CustomApiException(msg));
	///
	/// builder.AddJsonHttpSteps(&quot;external-api&quot;,
	///     jsonHttpClientServiceKey: &quot;api-http-client&quot;,
	///     httpClientName: &quot;external-api-client&quot;,
	///     settings: refitSettings);
	/// </code>
	/// </example>
	/// <seealso cref="IJsonHttpSteps"/>
	/// <seealso cref="RefitSettings"/>
	/// <seealso cref="HttpClientFactoryServiceCollectionExtensions.AddHttpClient(IServiceCollection, string)"/>
	public static IWorkflowWorkerBuilder AddJsonHttpSteps(
		this IWorkflowWorkerBuilder builder,
		string serviceKey,
		string? jsonHttpClientServiceKey = null,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Ensure the builder argument is not null
		ArgumentNullException.ThrowIfNull(builder);
		// Ensure serviceKey is not null or whitespace
		ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

		if (string.IsNullOrWhiteSpace(jsonHttpClientServiceKey))
		{
			// Default jsonHttpClientServiceKey to serviceKey if not provided
			jsonHttpClientServiceKey = serviceKey;
		}

		// Refit builds no JSON type metadata by itself: this lets it use reflection, for the settings below and for a caller's own
		ReflectionSupport.EnsureRegistered();
		builder.Services.AddJsonHttpClient(jsonHttpClientServiceKey, httpClientName, settings ?? CreateDefaultSettings());
		// The engine evaluates a request's path expression; a function the host registers with AddJmesPathFunction joins it
		builder.Services.AddJmesPath();

		// Register a keyed transient for IJsonHttpSteps using the provided serviceKey
		builder.Services.TryAddKeyedTransient<IJsonHttpSteps>(serviceKey, (provider, _) =>
		{
			// Resolve required HTTP client using the service key
			IJsonHttpClient httpClient = provider.GetRequiredKeyedService<IJsonHttpClient>(jsonHttpClientServiceKey);
			// Resolve the JMESPath engine, and the optional logger and meter factory
			IJmesPathEngine jmesPathEngine = provider.GetRequiredService<IJmesPathEngine>();
			ILogger<JsonHttpSteps>? logger = provider.GetService<ILogger<JsonHttpSteps>>();
			IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
			// Instantiate JsonHttpSteps with resolved dependencies
			return new JsonHttpSteps(httpClient, jmesPathEngine, logger, meterFactory);
		});

		// Register all steps annotated in IJsonHttpSteps interface for automatic discovery
		return builder.AddAnnotatedStepsFromInterface<IJsonHttpSteps>(serviceKey);
	}

	/// <summary>Registers the <see cref="IHttpSteps"/> steps, which call HTTP APIs through named connections.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to add the steps to.</param>
	/// <param name="serviceKey">
	/// The key the steps and their <see cref="HttpStepOptions"/> are registered under; the step names are <c>{serviceKey}/Http/Send</c>,
	/// <c>{serviceKey}/Http/Download</c>, <c>{serviceKey}/Http/Upload</c>, <c>{serviceKey}/Http/GraphQL</c> and <c>{serviceKey}/Http/Soap</c>.
	/// </param>
	/// <returns>The builder.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="serviceKey"/> is <see langword="null"/> or whitespace.</exception>
	/// <remarks>The host needs the connection services of <c>AddConnections</c>, and fails to start without them.</remarks>
	public static IWorkflowWorkerBuilder AddHttpSteps(this IWorkflowWorkerBuilder builder, string serviceKey)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

		_ = builder.Services.AddOptions<HttpStepOptions>(serviceKey)
			.Validate(static options => options.MaxInlineBytes > 0, "HttpStepOptions.MaxInlineBytes must be greater than zero.")
			.Validate<IServiceProviderIsService>(
				static (_, services) => services.IsService(typeof(IConnectionHttpClientProvider)),
				"AddHttpSteps needs the connection services: call AddConnections.")
			.ValidateOnStart();
		builder.Services.TryAddKeyedTransient<IHttpSteps>(serviceKey, (provider, _) => new HttpSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<IOptionsMonitor<HttpStepOptions>>().Get(serviceKey),
			provider.GetService<ILogger<HttpSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IHttpSteps>(serviceKey);
	}

	/// <summary>
	/// Creates the settings of a client that is given none. <c>ReflectionSupport.EnsureRegistered()</c> must have run.
	/// </summary>
	/// <returns>Settings with camel case names, enums as camel case text, numbers also read from text, a member typed as <see cref="object"/> read as
	/// a number, a string or a Boolean where the JSON value is one, and reflection for every type the context does not list.</returns>
	private static RefitSettings CreateDefaultSettings()
	{
		JsonSerializerOptions options = new(JsonSerializerDefaults.Web);
		options.AddReflectionConverters();
		return RefitSettings.ForJsonContext(new HttpStepsJsonSerializerContext(options), allowReflectionFallback: true);
	}
}
