// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// Explicit, so that nothing starts the image unasked: the DynamoDB Local license allows its use only to the holder of
// an AWS account in good standing.

namespace GoldBull.Berth.Modules.DynamoDb;

public sealed class DynamoDbContainerTest : IAsyncLifetime
{
	private readonly DynamoDbContainer _dynamoDbContainer = new DynamoDbBuilder(TestSession.GetImageFromDockerfile()).Build();

	static DynamoDbContainerTest()
	{
		Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", CommonCredentials.AWS_ACCESS_KEY);
		Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", CommonCredentials.AWS_SECRET_KEY);
	}

	public async ValueTask InitializeAsync() => await _dynamoDbContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _dynamoDbContainer.DisposeAsync();

	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ListBucketsReturnsHttpStatusCodeOk()
	{
		// Given
		var config = new AmazonDynamoDBConfig
		{
			ServiceURL = _dynamoDbContainer.GetConnectionString()
		};

		using var client = new AmazonDynamoDBClient(config);

		// When
		ListTablesResponse tables = await client.ListTablesAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, tables.HttpStatusCode);
		Assert.Equal(_dynamoDbContainer.GetConnectionString(), _dynamoDbContainer.GetConnectionString(ConnectionMode.Host));
	}

	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetItemReturnsPutItem()
	{
		// Given
		string id = Guid.NewGuid().ToString("D");

		string tableName = Guid.NewGuid().ToString("D");

		var config = new AmazonDynamoDBConfig
		{
			ServiceURL = _dynamoDbContainer.GetConnectionString()
		};

		using var client = new AmazonDynamoDBClient(config);

		var tableRequest = new CreateTableRequest
		{
			TableName = tableName,
			AttributeDefinitions = [new("Id", ScalarAttributeType.S)],
			KeySchema = [new("Id", KeyType.HASH)],
			ProvisionedThroughput = new ProvisionedThroughput(10, 5)
		};

		var putItemRequest = new PutItemRequest
		{
			TableName = tableName,
			Item = new Dictionary<string, AttributeValue> { { "Id", new AttributeValue { S = id } } }
		};

		var getItemRequest = new GetItemRequest
		{
			TableName = tableName,
			Key = new Dictionary<string, AttributeValue> { { "Id", new AttributeValue { S = id } } }
		};

		// When
		_ = await client.CreateTableAsync(tableRequest, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await client.PutItemAsync(putItemRequest, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		GetItemResponse itemResponse = await client.GetItemAsync(getItemRequest, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(id, itemResponse.Item.Values.Single().S);
	}
}
