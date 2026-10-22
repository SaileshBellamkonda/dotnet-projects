// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Internal;

using Microsoft.Extensions.Http.Resilience;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// A service provider with the real keyed ServiceNow Table API client (Refit, with the real response transformer) over a stub HTTP handler,
/// and the ticket-dedup activities on top of it.
/// </summary>
internal sealed class ServiceNowTestHost : IAsyncDisposable
{
	/// <summary>The client key and HTTP client name the host registers.</summary>
	public const string CLIENT_KEY = "ServiceNow";

	private readonly ServiceProvider _provider;

	private ServiceNowTestHost(ServiceProvider provider, StubServiceNowHandler handler, ServiceNowTicketDedupActivities activities, CapturingLogger<ServiceNowTicketDedupActivities> logger, TestMeterFactory meters)
	{
		_provider = provider;
		Handler = handler;
		Activities = activities;
		Logger = logger;
		Meters = meters;
	}

	/// <summary>
	/// Gets the stub that answers the requests and records them.
	/// </summary>
	/// <value>The stub handler.</value>
	public StubServiceNowHandler Handler { get; }

	/// <summary>
	/// Gets the activities under test.
	/// </summary>
	/// <value>The ServiceNow ticket-dedup activities.</value>
	public ServiceNowTicketDedupActivities Activities { get; }

	/// <summary>
	/// Gets the logger the activities write to.
	/// </summary>
	/// <value>The capturing logger.</value>
	public CapturingLogger<ServiceNowTicketDedupActivities> Logger { get; }

	/// <summary>
	/// Gets the meter factory the activities create their instruments from.
	/// </summary>
	/// <value>The test meter factory.</value>
	public TestMeterFactory Meters { get; }

	/// <summary>
	/// Creates a host whose stub answers every request with the supplied script.
	/// </summary>
	/// <param name="respond">Creates the response for a request.</param>
	/// <returns>The host; dispose it after the test.</returns>
	public static ServiceNowTestHost Create(Func<RecordedRequest, HttpResponseMessage> respond)
	{
		StubServiceNowHandler handler = new(respond);
		ServiceCollection services = new();
		services.AddHttpClient(CLIENT_KEY, client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => handler);
		services.AddServiceNowTableApiClient(CLIENT_KEY);
		// The HTTP retry layer stays on, as in production, but never waits: a transient status would otherwise take seconds per test.
		services.Configure<HttpRetryStrategyOptions>(CLIENT_KEY, static options => options.Delay = TimeSpan.Zero);

		ServiceProvider provider = services.BuildServiceProvider();
		CapturingLogger<ServiceNowTicketDedupActivities> logger = new();
		TestMeterFactory meters = new();
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(CLIENT_KEY);
		return new ServiceNowTestHost(provider, handler, new ServiceNowTicketDedupActivities(client, JsonLogicEngine.Default, logger, meters), logger, meters);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Meters.Dispose();
		await _provider.DisposeAsync().ConfigureAwait(false);
	}
}
