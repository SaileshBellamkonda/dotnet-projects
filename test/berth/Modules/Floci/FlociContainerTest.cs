// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using Amazon.S3.Model;
using Amazon.SimpleNotificationService.Model;
using Amazon.SQS.Model;

namespace GoldBull.Berth.Modules.Floci;

public sealed class FlociContainerTest : IAsyncLifetime
{
	private const string AWS_SERVICE = "Service";

	private static readonly BasicAWSCredentials _awsCredentials = new(FlociBuilder.ACCESS_KEY, FlociBuilder.SECRET_KEY);

	private readonly FlociContainer _flociContainer = new FlociBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync() => await _flociContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _flociContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[Trait(AWS_SERVICE, "cloudwatch")]
	public async Task CreateLogReturnsHttpStatusCodeOk()
	{
		// Given
		AmazonCloudWatchLogsConfig config = new()
		{
			ServiceURL = _flociContainer.GetConnectionString(),
			AuthenticationRegion = FlociBuilder.REGION
		};

		using AmazonCloudWatchLogsClient client = new(_awsCredentials, config);

		CreateLogGroupRequest logGroupRequest = new(Guid.NewGuid().ToString("D"));

		// When
		CreateLogGroupResponse logGroupResponse = await client.CreateLogGroupAsync(logGroupRequest, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, logGroupResponse.HttpStatusCode);
		Assert.Equal(_flociContainer.GetConnectionString(), _flociContainer.GetConnectionString(ConnectionMode.Host));
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[Trait(AWS_SERVICE, "dynamodb")]
	public async Task GetItemReturnsPutItem()
	{
		// Given
		string id = Guid.NewGuid().ToString("D");

		string tableName = Guid.NewGuid().ToString("D");

		AmazonDynamoDBConfig config = new()
		{
			ServiceURL = _flociContainer.GetConnectionString(),
			AuthenticationRegion = FlociBuilder.REGION
		};

		using AmazonDynamoDBClient client = new(_awsCredentials, config);

		CreateTableRequest tableRequest = new()
		{
			TableName = tableName,
			AttributeDefinitions = [new("Id", ScalarAttributeType.S)],
			KeySchema = [new("Id", KeyType.HASH)],
			ProvisionedThroughput = new ProvisionedThroughput(10, 5)
		};

		PutItemRequest putItemRequest = new()
		{
			TableName = tableName,
			Item = new Dictionary<string, AttributeValue> { { "Id", new AttributeValue { S = id } } }
		};

		GetItemRequest getItemRequest = new()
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

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[Trait(AWS_SERVICE, "s3")]
	public async Task ListBucketsReturnsHttpStatusCodeOk()
	{
		// Given
		AmazonS3Config config = new()
		{
			ServiceURL = _flociContainer.GetConnectionString(),
			AuthenticationRegion = FlociBuilder.REGION
		};

		using AmazonS3Client client = new(_awsCredentials, config);

		// When
		ListBucketsResponse buckets = await client.ListBucketsAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, buckets.HttpStatusCode);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[Trait(AWS_SERVICE, "sns")]
	public async Task CreateTopicReturnsHttpStatusCodeOk()
	{
		// Given
		AmazonSimpleNotificationServiceConfig config = new()
		{
			ServiceURL = _flociContainer.GetConnectionString(),
			AuthenticationRegion = FlociBuilder.REGION
		};

		using AmazonSimpleNotificationServiceClient client = new(_awsCredentials, config);

		// When
		CreateTopicResponse topicResponse = await client.CreateTopicAsync(Guid.NewGuid().ToString("D"), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, topicResponse.HttpStatusCode);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[Trait(AWS_SERVICE, "sqs")]
	public async Task CreateQueueReturnsHttpStatusCodeOk()
	{
		// Given
		AmazonSQSConfig config = new()
		{
			ServiceURL = _flociContainer.GetConnectionString(),
			AuthenticationRegion = FlociBuilder.REGION
		};

		using AmazonSQSClient client = new(_awsCredentials, config);

		// When
		CreateQueueResponse queueResponse = await client.CreateQueueAsync(Guid.NewGuid().ToString("D"), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, queueResponse.HttpStatusCode);
	}
}
