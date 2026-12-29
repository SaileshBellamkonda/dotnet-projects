// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Qdrant;

public sealed class QdrantSecureContainerTest : IAsyncLifetime
{
	private static readonly string _apiKey = Guid.NewGuid().ToString("D");

	private static readonly string _commonName = PemCertificate.Instance.CommonName;

	private static readonly string _certificate = PemCertificate.Instance.Certificate;

	private static readonly string _certificateKey = PemCertificate.Instance.CertificateKey;

	private static readonly string _thumbprint = PemCertificate.Instance.Thumbprint;

	private readonly QdrantContainer _qdrantContainer = new QdrantBuilder(TestSession.GetImageFromDockerfile())
		// # --8<-- [start:ConfigureQdrantContainerApiKey]
		.WithApiKey(_apiKey)
		// # --8<-- [end:ConfigureQdrantContainerApiKey]

		// # --8<-- [start:ConfigureQdrantContainerCertificate]
		.WithCertificate(_certificate, _certificateKey)
		// # --8<-- [end:ConfigureQdrantContainerCertificate]
		.Build();

	public async ValueTask InitializeAsync() => await _qdrantContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _qdrantContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[SuppressMessage("Security", "CA5400:Ensure HttpClient certificate revocation list check is not disabled", Justification = "The handler accepts one self-signed certificate by its thumbprint; there is no revocation list.")]
	public async Task HealthReturnsValidResponse()
	{
		// Given
		// # --8<-- [start:ConfigureQdrantClientCertificate-1]
		using var httpMessageHandler = new HttpClientHandler();
		httpMessageHandler.ServerCertificateCustomValidationCallback = CertificateValidation.Thumbprint(_thumbprint);

		using var httpClient = new HttpClient(httpMessageHandler);
		httpClient.DefaultRequestHeaders.Host = _commonName;
		// # --8<-- [end:ConfigureQdrantClientCertificate-1]

		// # --8<-- [start:ConfigureQdrantClientApiKey]
		httpClient.DefaultRequestHeaders.Add("api-key", _apiKey);
		// # --8<-- [end:ConfigureQdrantClientApiKey]

		// # --8<-- [start:ConfigureQdrantClientCertificate-2]
		var grpcChannelOptions = new GrpcChannelOptions
		{
			HttpClient = httpClient
		};

		using var grpcChannel = GrpcChannel.ForAddress(_qdrantContainer.GetGrpcConnectionString(), grpcChannelOptions);

		using var grpcClient = new QdrantGrpcClient(grpcChannel);

		using var client = new QdrantClient(grpcClient);
		// # --8<-- [end:ConfigureQdrantClientCertificate-2]

		// When
		HealthCheckReply response = await client.HealthAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.NotEmpty(response.Title);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[SuppressMessage("Security", "CA5400:Ensure HttpClient certificate revocation list check is not disabled", Justification = "The handler accepts one self-signed certificate by its thumbprint; there is no revocation list.")]
	public async Task HealthWithoutApiKeyReturnsUnauthenticated()
	{
		// Given
		using var httpMessageHandler = new HttpClientHandler();
		httpMessageHandler.ServerCertificateCustomValidationCallback = CertificateValidation.Thumbprint(_thumbprint);

		using var httpClient = new HttpClient(httpMessageHandler);
		httpClient.DefaultRequestHeaders.Host = _commonName;

		var grpcChannelOptions = new GrpcChannelOptions
		{
			HttpClient = httpClient
		};

		using var grpcChannel = GrpcChannel.ForAddress(_qdrantContainer.GetGrpcConnectionString(), grpcChannelOptions);

		using var grpcClient = new QdrantGrpcClient(grpcChannel);

		using var client = new QdrantClient(grpcClient);

		// When
		RpcException exception = await Assert.ThrowsAsync<RpcException>(() => client.HealthAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Equal(StatusCode.Unauthenticated, exception.Status.StatusCode);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task HealthWithoutCertificateValidationReturnsSecureConnectionError()
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new Uri(_qdrantContainer.GetHttpConnectionString());
		httpClient.DefaultRequestHeaders.Host = _commonName;
		httpClient.DefaultRequestHeaders.Add("api-key", _apiKey);

		// When
		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(() => httpClient.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpRequestError.SecureConnectionError, exception.HttpRequestError);
	}
}
