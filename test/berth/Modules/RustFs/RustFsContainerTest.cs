namespace GoldBull.Berth.Modules.RustFs;

public sealed class RustFsContainerTest : IAsyncLifetime
{
	// Other keys than the defaults, so that a server that ignores the settings rejects the calls.
	private readonly RustFsContainer _rustFsContainer = new RustFsBuilder(TestSession.GetImageFromDockerfile())
		.WithAccessKey("berthaccess")
		.WithSecretKey("berthsecret123")
		.Build();

	public async ValueTask InitializeAsync()
		=> await _rustFsContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _rustFsContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetObjectReturnsPutObject()
	{
		// Given
		string bucketName = Guid.NewGuid().ToString("D");
		string content = Guid.NewGuid().ToString("D");

		using AmazonS3Client client = new(
			new BasicAWSCredentials(_rustFsContainer.AccessKey, _rustFsContainer.SecretKey),
			new AmazonS3Config { ServiceURL = _rustFsContainer.GetConnectionString(), ForcePathStyle = true });

		// When
		_ = await client.PutBucketAsync(bucketName, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await client.PutObjectAsync(new PutObjectRequest { BucketName = bucketName, Key = "object", ContentBody = content }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using GetObjectResponse response = await client.GetObjectAsync(bucketName, "object", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using StreamReader reader = new(response.ResponseStream);

		// Then
		Assert.Equal(content, await reader.ReadToEndAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(_rustFsContainer.GetConnectionString(), _rustFsContainer.GetConnectionString(ConnectionMode.Host));
	}
}
