// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Activities;
using GoldBull.Agent.DTFx.Test.Activities.Impl;
using GoldBull.Agent.DTFx.Test.Orchestrators;
using GoldBull.DTFx.Activities.Data;
using GoldBull.DTFx.Activities.Http;

using Npgsql;

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// Composes a worker host the way a runnable host composes its own: the test activities registered under their two keys, plus, per scenario, the JSON HTTP activities
/// over a canned handler or the database activities over Npgsql.
/// </summary>
internal static class SampleHosts
{
	/// <summary>The key of the first activity client, as the sample registers it.</summary>
	public const string SERVICE_ONE = "service1";

	/// <summary>The key of the second activity client, as the sample registers it.</summary>
	public const string SERVICE_TWO = "service2";

	/// <summary>The name of the HTTP client (and of the JSON HTTP activity registration) the sample orchestrations call.</summary>
	public const string WEATHER_CLIENT = "Weather";

	/// <summary>The name of the database options (and of the database activity registration) the sample orchestrations use.</summary>
	public const string DATABASE_NAME = "PTest";

	/// <summary>The base address the sample configures for the weather client. Nothing listens there: the tests answer every request from a canned handler.</summary>
	private const string WEATHER_ADDRESS = "http://localhost:5246";

	/// <summary>Starts a host that runs the given orchestrations next to the test activities.</summary>
	/// <param name="configureServices">Registers further services; <see langword="null"/> for none.</param>
	/// <param name="configureWorker">Registers the orchestrations and any further activities the scenario needs.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	public static Task<DurableTaskTestHost> StartAsync(
		Action<IServiceCollection>? configureServices,
		Action<IDurableTaskWorkerBuilder> configureWorker,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(configureWorker);

		return DurableTaskTestHost.StartAsync(
			services =>
			{
				// The sample registers one implementation under two keys; the orchestrations address each with its own activity client.
				_ = services.AddKeyedTransient<ITestActivities, TestActivities>(SERVICE_ONE);
				_ = services.AddKeyedTransient<ITestActivities, TestActivities>(SERVICE_TWO);
				configureServices?.Invoke(services);
			},
			worker =>
			{
				_ = worker.AddAnnotatedActivitiesFromInterface<ITestActivities>(SERVICE_ONE);
				_ = worker.AddAnnotatedActivitiesFromInterface<ITestActivities>(SERVICE_TWO);
				configureWorker(worker);
			},
			cancellationToken);
	}

	/// <summary>Starts a host whose JSON HTTP activities talk to the weather client, which answers from a canned handler.</summary>
	/// <param name="weather">The handler that answers every request of the weather client.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	public static Task<DurableTaskTestHost> StartWithWeatherAsync(CannedJsonHttpHandler weather, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(weather);

		return StartAsync(
			services => _ = services.AddHttpClient(WEATHER_CLIENT)
				.ConfigureHttpClient(client => client.BaseAddress = new Uri(WEATHER_ADDRESS))
				.ConfigurePrimaryHttpMessageHandler(() => weather),
			worker =>
			{
				_ = worker.AddAnnotatedOrchestrationsFrom(typeof(TestOrchestration1));
				_ = worker.AddJsonHttpActivities(WEATHER_CLIENT);
			},
			cancellationToken);
	}

	/// <summary>Starts a host whose database activities talk to a PostgreSQL server over Npgsql.</summary>
	/// <param name="connectionString">The connection string of the database the activities use.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	public static Task<DurableTaskTestHost> StartWithDatabaseAsync(string connectionString, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

		return StartAsync(
			services =>
			{
				// The sample registers the Npgsql provider factory under its own name and points the database options at it.
				DbProviderFactories.RegisterFactory(nameof(Npgsql), NpgsqlFactory.Instance);
				_ = services.AddOptions<DatabaseOptions>(DATABASE_NAME).Configure(options =>
				{
					options.ProviderName = nameof(Npgsql);
					options.ConnectionString = connectionString;
				});
			},
			worker =>
			{
				_ = worker.AddAnnotatedOrchestrationsFrom(typeof(TestOrchestration1));
				_ = worker.AddDatabaseActivities(DATABASE_NAME);
			},
			cancellationToken);
	}
}
