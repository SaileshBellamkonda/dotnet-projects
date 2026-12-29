// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using InfluxDB.Client.Core.Flux.Domain;

namespace GoldBull.Berth.Modules.InfluxDb;

public sealed class InfluxDbContainerTest : IAsyncLifetime
{
	private const string ADMIN_TOKEN = "YOUR_API_TOKEN";

	private readonly InfluxDbContainer _influxDbContainer = new InfluxDbBuilder(TestSession.GetImageFromDockerfile()).WithAdminToken(ADMIN_TOKEN).Build();

	public async ValueTask InitializeAsync() => await _influxDbContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _influxDbContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task PingReturnsTrue()
	{
		// Given
		using var client = new InfluxDBClient(_influxDbContainer.GetAddress(), ADMIN_TOKEN);

		// When
		bool result = await client.PingAsync()
			.ConfigureAwait(true);

		// Then
		Assert.True(result);
		Assert.Equal(_influxDbContainer.GetAddress(), _influxDbContainer.GetConnectionString());
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task PointQueryReturnsWrittenPoint()
	{
		// Given
		const string query = "from(bucket:\"" + InfluxDbBuilder.DEFAULT_BUCKET + "\") |> range(start: 0)";

		const string regionTagName = "region";

		const string regionTagValue = "eu-central-1";

		const double temperature = 55d;

		using var client = new InfluxDBClient(_influxDbContainer.GetAddress(), ADMIN_TOKEN);
		QueryApi queryApi = client.GetQueryApi();
		WriteApiAsync writeApi = client.GetWriteApiAsync();

		PointData point = PointData
			.Measurement("temperature")
			.Field("value", temperature)
			.Tag(regionTagName, regionTagValue)
			.Timestamp(DateTime.UtcNow, WritePrecision.Ns);

		// When
		await writeApi.WritePointAsync(point, InfluxDbBuilder.DEFAULT_BUCKET, InfluxDbBuilder.DEFAULT_ORGANIZATION, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		List<FluxTable> fluxTables = await queryApi.QueryAsync(query, InfluxDbBuilder.DEFAULT_ORGANIZATION, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Dictionary<string, object> recordValues = fluxTables.Single().Records.Single().Values;

		// Then
		Assert.Equal(regionTagValue, recordValues[regionTagName]);
		Assert.Equal(temperature, recordValues["_value"]);
	}
}
