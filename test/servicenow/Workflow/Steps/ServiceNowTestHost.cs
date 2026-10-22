// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Internal;

using Microsoft.Extensions.Http.Resilience;

namespace GoldBull.ServiceNow.Workflow.Steps;

/// <summary>
/// A service provider built through the real <c>AddITSMServiceNowTicketDedupSteps</c> registration: the real keyed ServiceNow Table API
/// client (Refit, with the real response transformer) over a stub HTTP handler, and the ticket-dedup steps on top of it.
/// </summary>
/// <remarks>
/// The client registration installs an HTTP retry layer on its named <see cref="HttpClient"/>. By default the host turns that layer off
/// (a predicate that handles nothing), so a test sees exactly one HTTP request per call and the status it scripted. A test of the layer
/// itself passes <c>httpRetry: true</c>, which keeps the production rules and defaults but sets the retry delay to zero. A test of the HTTP timeout
/// passes <c>httpClientTimeout</c>, which replaces the <see cref="HttpClient.Timeout"/> of the named client (100 seconds by default).
/// </remarks>
internal sealed class ServiceNowTestHost : IAsyncDisposable
{
	/// <summary>The client key and HTTP client name the host registers.</summary>
	public const string CLIENT_KEY = "ServiceNow";

	private readonly ServiceProvider _provider;

	private ServiceNowTestHost(ServiceProvider provider, StubServiceNowHandler handler, ITicketDedupSteps steps, CapturingLogger<ServiceNowTicketDedupSteps> logger, TestMeterFactory meters)
	{
		_provider = provider;
		Handler = handler;
		Steps = steps;
		Logger = logger;
		Meters = meters;
	}

	/// <summary>
	/// Gets the stub that answers the requests and records them.
	/// </summary>
	/// <value>The stub handler.</value>
	public StubServiceNowHandler Handler { get; }

	/// <summary>
	/// Gets the steps under test, resolved from the container as a host would.
	/// </summary>
	/// <value>The ServiceNow ticket-dedup steps.</value>
	public ITicketDedupSteps Steps { get; }

	/// <summary>
	/// Gets the logger the steps write to.
	/// </summary>
	/// <value>The capturing logger.</value>
	public CapturingLogger<ServiceNowTicketDedupSteps> Logger { get; }

	/// <summary>
	/// Gets the meter factory the steps create their instruments from.
	/// </summary>
	/// <value>The test meter factory.</value>
	public TestMeterFactory Meters { get; }

	/// <summary>
	/// Creates a host whose stub answers every request with the supplied script.
	/// </summary>
	/// <param name="respond">Creates the response for a request. It runs once per request that reaches the stub, so with <paramref name="httpRetry"/> a retried request runs it again.</param>
	/// <param name="httpRetry"><see langword="true"/> to keep the HTTP retry layer on, with a zero delay; <see langword="false"/> (the default) to turn it off.</param>
	/// <param name="httpClientTimeout">The <see cref="HttpClient.Timeout"/> of the named HTTP client, or <see langword="null"/> (the default) to keep the default of 100 seconds.</param>
	/// <returns>The host; dispose it after the test.</returns>
	public static ServiceNowTestHost Create(Func<RecordedRequest, HttpResponseMessage> respond, bool httpRetry = false, TimeSpan? httpClientTimeout = null)
	{
		StubServiceNowHandler handler = new(respond);
		CapturingLogger<ServiceNowTicketDedupSteps> logger = new();
		TestMeterFactory meters = new();

		ServiceCollection services = new();
		services.AddHttpClient(CLIENT_KEY, client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => handler);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps(tableApiClientServiceKey: CLIENT_KEY));
		services.Configure<HttpRetryStrategyOptions>(CLIENT_KEY, options =>
		{
			if (httpRetry)
			{
				options.Delay = TimeSpan.Zero;
			}
			else
			{
				options.ShouldHandle = static _ => ValueTask.FromResult(false);
			}
		});

		if (httpClientTimeout is { } timeout)
		{
			// Added after the client registration, so that it applies to the client the registration builds and wins over any earlier setting.
			services.AddHttpClient(CLIENT_KEY).ConfigureHttpClient(client => client.Timeout = timeout);
		}

		// Registered last so these replace whatever the registrations above put in place: the steps resolve them as optional services.
		services.AddSingleton<ILogger<ServiceNowTicketDedupSteps>>(logger);
		services.AddSingleton<IMeterFactory>(meters);

		ServiceProvider provider = services.BuildServiceProvider();
		return new ServiceNowTestHost(provider, handler, provider.GetRequiredService<ITicketDedupSteps>(), logger, meters);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Meters.Dispose();
		await _provider.DisposeAsync().ConfigureAwait(false);
	}
}
