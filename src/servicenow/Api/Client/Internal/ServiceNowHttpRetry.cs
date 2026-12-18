// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Http.Resilience;

using Polly;
using Polly.Retry;

namespace GoldBull.ServiceNow.Api.Client.Internal;

/// <summary>
/// Installs the retry-only resilience handler shared by every <c>AddServiceNow*ApiClient</c> registration.
/// </summary>
/// <remarks>
/// <para>
/// The handler is a single Polly retry strategy over the named <see cref="HttpClient"/>, configured from the named
/// <see cref="HttpRetryStrategyOptions"/> whose name equals the HTTP client name. It is deliberately not the standard
/// resilience pipeline: the standard pipeline's 10 second attempt timeout, 30 second total timeout and circuit breaker
/// would change every existing ServiceNow call, including large imports and attachment uploads.
/// </para>
/// <para>
/// The handler is installed once per HTTP client name, and so is the credential-safe logger of the client (<c>UseCredentialSafeLogging</c>): its
/// records name the method, the address and the status of each attempt, never a header or a query value. Several client registrations (Table, Import, Attachment, unified)
/// commonly share one name, and each would otherwise add its own retry layer and multiply the attempts.
/// </para>
/// <para>
/// Three rules are layered over the options after the host has configured them (see <see cref="HardenOptions"/>), so they
/// hold regardless of registration order:
/// </para>
/// <list type="bullet">
///   <item>Requests with a safe method (GET, HEAD, OPTIONS) are retried for whatever the configured predicate handles
///   (by default <see cref="HttpRequestException"/>, 408, 429 and 5xx).</item>
///   <item>Requests with any other method (POST, PUT, PATCH, DELETE) are retried on 429 only, because the server rejected
///   the call before processing it; a 5xx or a transport failure gives no such guarantee, so an Import Set POST is never
///   replayed after one. A request whose content is a stream (an attachment upload) is replayed only if the stream can be rewound: a stream that cannot (a network
///   or pipe stream) cannot be sent twice, so the retry of its rejected request fails with an <see cref="InvalidOperationException"/> instead of sending an empty file.</item>
///   <item><see cref="RetryStrategyOptions{TResult}.MaxDelay"/> (30 seconds unless configured) caps every delay, including
///   the <c>Retry-After</c> header and any custom delay generator.</item>
/// </list>
/// </remarks>
internal static class ServiceNowHttpRetry
{
	/// <summary>
	/// The name of the resilience pipeline added to each ServiceNow HTTP client. Appears in resilience telemetry.
	/// </summary>
	internal const string PIPELINE_NAME = "servicenow-retry";

	/// <summary>
	/// The delay cap applied when the host configures no <see cref="RetryStrategyOptions{TResult}.MaxDelay"/>.
	/// </summary>
	private static readonly TimeSpan _defaultMaxDelay = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Adds the ServiceNow retry handler to the HTTP client named <paramref name="httpClientName"/> unless an earlier
	/// registration already did.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to register the handler and its options on.</param>
	/// <param name="httpClientName">The name of the HTTP client; also the name of its <see cref="HttpRetryStrategyOptions"/>.</param>
	/// <remarks>
	/// Idempotence is a marker singleton per client name, so it holds across the four registration methods and across
	/// repeated calls. Names are compared ordinally, like <see cref="IHttpClientFactory"/> client names and named options.
	/// </remarks>
	internal static void Add(IServiceCollection services, string httpClientName)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(httpClientName);

		if (services.Any(descriptor => descriptor.ImplementationInstance is InstalledMarker marker
			&& string.Equals(marker.HttpClientName, httpClientName, StringComparison.Ordinal)))
		{
			return;
		}

		services.AddSingleton(new InstalledMarker(httpClientName));

		// First in the chain, so that it sees a call once, with the retries inside it.
		services.Configure<HttpClientFactoryOptions>(httpClientName,
			static options => options.HttpMessageHandlerBuilderActions.Add(static builder => builder.AdditionalHandlers.Insert(0, new ServiceNowTelemetryHandler())));

		services.AddOptions<HttpRetryStrategyOptions>(httpClientName).PostConfigure(HardenOptions);

		IHttpClientBuilder clientBuilder = services.AddHttpClient(httpClientName);
		clientBuilder.AddResilienceHandler(PIPELINE_NAME, (builder, context) =>
		{
			context.EnableReloads<HttpRetryStrategyOptions>(httpClientName);
			builder.AddRetry(context.GetOptions<HttpRetryStrategyOptions>(httpClientName));
		});

		// The host sets the credential on this client (a default header, or an OAuth2 handler), and the factory's default loggers write header
		// values into their records. The safe logger shares this once-per-name guard, so a host's AddDefaultLogger() after the first registration stays.
		_ = clientBuilder.UseCredentialSafeLogging();
	}

	/// <summary>
	/// Applies the ServiceNow delay cap and method-safety rules on top of the options the host configured.
	/// </summary>
	/// <param name="options">The named options instance, after every <c>Configure</c> action has run.</param>
	/// <remarks>
	/// Runs once per options instance (the options factory creates a new instance on each reload), so the wrappers never
	/// nest. A post-configure action, not a configure default, so a host's <c>Configure</c> may be registered before or
	/// after the client and the rules still apply to its final values.
	/// </remarks>
	private static void HardenOptions(HttpRetryStrategyOptions options)
	{
		Func<OnRetryArguments<HttpResponseMessage>, ValueTask>? onRetry = options.OnRetry;
		options.OnRetry = arguments =>
		{
			ServiceNowTelemetry.Retried(arguments.Context.GetRequestMessage());
			return onRetry?.Invoke(arguments) ?? ValueTask.CompletedTask;
		};

		TimeSpan maxDelay = options.MaxDelay ??= _defaultMaxDelay;

		Func<RetryPredicateArguments<HttpResponseMessage>, ValueTask<bool>> shouldHandle = options.ShouldHandle;
		options.ShouldHandle = async arguments =>
		{
			if (!await shouldHandle(arguments).ConfigureAwait(false))
			{
				return false;
			}

			HttpRequestMessage? request = arguments.Context.GetRequestMessage();
			return (request is not null && IsSafeMethod(request.Method))
				|| arguments.Outcome.Result?.StatusCode == HttpStatusCode.TooManyRequests;
		};

		// The built-in Retry-After generator is not covered by MaxDelay (Polly ignores MaxDelay for generated delays), so
		// the cap is applied here, on whatever generator the final options carry.
		Func<RetryDelayGeneratorArguments<HttpResponseMessage>, ValueTask<TimeSpan?>>? delayGenerator = options.DelayGenerator;
		if (delayGenerator is not null)
		{
			options.DelayGenerator = async arguments =>
			{
				TimeSpan? delay = await delayGenerator(arguments).ConfigureAwait(false);
				return delay > maxDelay ? maxDelay : delay;
			};
		}
	}

	/// <summary>
	/// Determines whether <paramref name="method"/> is a safe HTTP method, one that never changes server state and so can
	/// be replayed after any transient failure.
	/// </summary>
	/// <param name="method">The HTTP method of the request.</param>
	/// <returns><see langword="true"/> for GET, HEAD and OPTIONS; otherwise <see langword="false"/>.</returns>
	private static bool IsSafeMethod(HttpMethod method)
		=> method == HttpMethod.Get || method == HttpMethod.Head || method == HttpMethod.Options;

	/// <summary>
	/// Marks that the ServiceNow retry handler is installed on the HTTP client named <see cref="HttpClientName"/>.
	/// </summary>
	/// <param name="HttpClientName">The name of the HTTP client the handler was installed on.</param>
	private sealed record InstalledMarker(string HttpClientName);
}
