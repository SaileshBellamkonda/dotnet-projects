// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Internal;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// A service provider with the real keyed ServiceNow Table API client (Refit, with the real response transformer) over a stub HTTP handler,
/// and the Table API activities on top of it.
/// </summary>
internal sealed class ServiceNowTableApiActivitiesHost : IAsyncDisposable
{
	/// <summary>The client key and HTTP client name the host registers.</summary>
	public const string CLIENT_KEY = "ServiceNow";

	private readonly ServiceProvider _provider;

	private ServiceNowTableApiActivitiesHost(ServiceProvider provider, StubServiceNowHandler handler, ServiceNowTableApiActivities activities, TestMeterFactory meters)
	{
		_provider = provider;
		Handler = handler;
		Activities = activities;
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
	/// <value>The ServiceNow Table API activities.</value>
	public ServiceNowTableApiActivities Activities { get; }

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
	public static ServiceNowTableApiActivitiesHost Create(Func<RecordedRequest, HttpResponseMessage> respond)
	{
		StubServiceNowHandler handler = new(respond);
		ServiceCollection services = new();
		services.AddHttpClient(CLIENT_KEY, client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => handler);
		// Registered as a worker host does it: the activities of the V2 operations send types of the host
		services.AddDurableTaskWorker(static builder => builder.AddITSMServiceNowTableApiActivities(tableApiClientServiceKey: CLIENT_KEY));

		ServiceProvider provider = services.BuildServiceProvider();
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(CLIENT_KEY);
		TestMeterFactory meters = new();
		return new ServiceNowTableApiActivitiesHost(provider, handler, new ServiceNowTableApiActivities(client, logger: null, meters), meters);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Meters.Dispose();
		await _provider.DisposeAsync().ConfigureAwait(false);
	}
}
