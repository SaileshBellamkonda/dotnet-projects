// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.FakeGcsServer;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit runs public test classes only.")]
public sealed class FakeGcsServerContainerTest : IAsyncLifetime
{
	private readonly FakeGcsServerContainer _fakeGcsServerContainer = new FakeGcsServerBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _fakeGcsServerContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _fakeGcsServerContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task DownloadObjectReturnsUploadObject()
	{
		// Given
		const string helloWorld = "Hello, World!";

		using MemoryStream writeStream = new MemoryStream(Encoding.Default.GetBytes(helloWorld));

		using MemoryStream readStream = new MemoryStream();

		string project = Guid.NewGuid().ToString("D");

		string bucket = Guid.NewGuid().ToString("D");

		string fileName = Path.GetRandomFileName();

		StorageClientBuilder storageClientBuilder = new StorageClientBuilder();
		storageClientBuilder.UnauthenticatedAccess = true;
		storageClientBuilder.BaseUri = _fakeGcsServerContainer.GetConnectionString();

		// When
		StorageClient client = await storageClientBuilder.BuildAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await client.CreateBucketAsync(project, bucket, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await client.UploadObjectAsync(bucket, fileName, "text/plain", writeStream, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await client.DownloadObjectAsync(bucket, fileName, readStream, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(helloWorld, Encoding.Default.GetString(readStream.ToArray()));
		Assert.Equal(_fakeGcsServerContainer.GetConnectionString(), _fakeGcsServerContainer.GetConnectionString(ConnectionMode.Host));
	}
}
