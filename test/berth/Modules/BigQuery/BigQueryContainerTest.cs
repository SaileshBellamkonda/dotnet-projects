// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.BigQuery;

public sealed class BigQueryContainerTest : IAsyncLifetime
{
	private readonly BigQueryContainer _bigQueryContainer = new BigQueryBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync() => await _bigQueryContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _bigQueryContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ExecuteQueryReturnsInsertRow()
	{
		// Given
		DateTime utcNow = DateTime.UtcNow;

		// Storing DateTime.UtcNow in BigQuery loses precision. The query result differs
		// in the last digit. Truncating milliseconds prevents running into this issue.
		DateTime utcNowWithoutMilliseconds = new(utcNow.Year, utcNow.Month, utcNow.Day, utcNow.Hour, utcNow.Minute, utcNow.Second, DateTimeKind.Utc);

		BigQueryClientBuilder bigQueryClientBuilder = new()
		{
			BaseUri = _bigQueryContainer.GetEmulatorEndpoint(),
			ProjectId = BigQueryBuilder.DEFAULT_PROJECT_ID,
			Credential = new Credential()
		};

		TableSchemaBuilder tableSchemaBuilder = new()
		{
			{ "player", BigQueryDbType.String },
			{ "gameStarted", BigQueryDbType.DateTime },
			{ "score", BigQueryDbType.Int64 }
		};
		Google.Apis.Bigquery.v2.Data.TableSchema tableSchema = tableSchemaBuilder.Build();

		BigQueryInsertRow expectedRow = new()
		{
			{ "player", "Bob" },
			{ "gameStarted", utcNowWithoutMilliseconds },
			{ "score", 85L }
		};

		using BigQueryClient bigQueryClient = await bigQueryClientBuilder.BuildAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		BigQueryDataset dataset = await bigQueryClient.GetOrCreateDatasetAsync("mydata", cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		BigQueryTable table = await dataset.CreateTableAsync("scores", tableSchema, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await table.InsertRowAsync(expectedRow, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		BigQueryResults results = await bigQueryClient.ExecuteQueryAsync($"SELECT * FROM {table}", null, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		BigQueryRow item = Assert.Single(results);
		Assert.Equal(expectedRow["player"], item["player"]);
		Assert.Equal(expectedRow["gameStarted"], results.Single()["gameStarted"]);
		Assert.Equal(expectedRow["score"], results.Single()["score"]);
		Assert.Equal(_bigQueryContainer.GetEmulatorEndpoint(), _bigQueryContainer.GetConnectionString());
	}

	private sealed class Credential : ICredential
	{
		public void Initialize(ConfigurableHttpClient httpClient)
		{
		}

		public Task<string> GetAccessTokenForRequestAsync(string authUri, CancellationToken cancellationToken) => Task.FromResult(string.Empty);
	}
}
