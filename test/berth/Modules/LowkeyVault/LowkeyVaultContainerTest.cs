// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using Azure;

namespace GoldBull.Berth.Modules.LowkeyVault;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class LowkeyVaultContainerTest : IAsyncLifetime
{
	private readonly LowkeyVaultContainer _lowkeyVaultContainer = new LowkeyVaultBuilder(TestSession.GetImageFromDockerfile()).Build();

	protected abstract TokenCredential GetTokenCredential();

	public async ValueTask InitializeAsync() => await _lowkeyVaultContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ServerCertificateValidationSucceedsWithTrustedCertificate()
	{
		// Given
		X509Certificate2Collection certificates = await _lowkeyVaultContainer.GetCertificateAsync();

		using var httpMessageHandler = new HttpClientHandler();
		// The server always presents a certificate.
		httpMessageHandler.ServerCertificateCustomValidationCallback = (_, cert, _, _) => certificates.IndexOf(cert!) > -1;

		using var httpClient = new HttpClient(httpMessageHandler);
		httpClient.BaseAddress = new Uri(_lowkeyVaultContainer.GetBaseAddress());

		// When
		using var httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, "management/vault");

		using HttpResponseMessage httpResponseMessage = await httpClient.SendAsync(httpRequestMessage, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponseMessage.StatusCode);
		Assert.Equal(_lowkeyVaultContainer.GetBaseAddress(), _lowkeyVaultContainer.GetConnectionString());
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetSecretReturnsSetSecret()
	{
		// Given
		const string secretName = "name";

		const string secretValue = "value";

		string baseAddress = _lowkeyVaultContainer.GetBaseAddress();

		var secretClient = new SecretClient(new Uri(baseAddress), GetTokenCredential(), GetSecretClientOptions());

		await secretClient.SetSecretAsync(secretName, secretValue, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		Response<KeyVaultSecret> keyVaultSecret = await secretClient.GetSecretAsync(secretName, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.NotNull(keyVaultSecret.Value);
		Assert.Equal(secretName, keyVaultSecret.Value.Name);
		Assert.Equal(secretValue, keyVaultSecret.Value.Value);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task DownloadCertificateReturnsCreatedCertificate()
	{
		// Given
		const string certificateName = "certificate";

		const string subject = "CN=localhost";

		string baseAddress = _lowkeyVaultContainer.GetBaseAddress();

		var certificateClient = new CertificateClient(new Uri(baseAddress), GetTokenCredential(), GetCertificateClientOptions());

		var certificatePolicy = new CertificatePolicy("self", subject)
		{
			KeyType = CertificateKeyType.Rsa,
			KeySize = 2048,
			ContentType = CertificateContentType.Pem,
			Exportable = true,
			ValidityInMonths = 12
		};

		// When
		CertificateOperation certificateOperation = await certificateClient.StartCreateCertificateAsync(certificateName, certificatePolicy, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await certificateOperation.WaitForCompletionAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Response<X509Certificate2> response = await certificateClient.DownloadCertificateAsync(certificateName, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using X509Certificate2 certificate = response.Value;

		// Then
		Assert.Equal(subject, certificate.Subject);
		Assert.NotNull(certificate.GetRSAPublicKey());
		Assert.NotNull(certificate.GetRSAPrivateKey());
	}

	protected virtual ValueTask DisposeAsyncCore() => _lowkeyVaultContainer.DisposeAsync();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The transport owns the handler, which lives as long as the client of the test.")]
	private static SecretClientOptions GetSecretClientOptions()
	{
		var httpMessageHandler = new HttpClientHandler
		{
			ServerCertificateCustomValidationCallback = (_, _, _, _) => true
		};

		var secretClientOptions = new SecretClientOptions
		{
			Transport = new HttpClientTransport(httpMessageHandler),
			DisableChallengeResourceVerification = true
		};
		return secretClientOptions;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The transport owns the handler, which lives as long as the client of the test.")]
	private static CertificateClientOptions GetCertificateClientOptions()
	{
		var httpMessageHandler = new HttpClientHandler
		{
			ServerCertificateCustomValidationCallback = (_, _, _, _) => true
		};

		var secretClientOptions = new CertificateClientOptions
		{
			Transport = new HttpClientTransport(httpMessageHandler),
			DisableChallengeResourceVerification = true
		};
		return secretClientOptions;
	}

	[UsedImplicitly]
	public sealed class AzureCredentialConfiguration : LowkeyVaultContainerTest
	{
		protected override TokenCredential GetTokenCredential()
		{
			// This isn't a recommended approach. It stops you from running multiple containers
			// at the same time.
			const EnvironmentVariableTarget envVarTarget = EnvironmentVariableTarget.Process;
			Environment.SetEnvironmentVariable("IDENTITY_ENDPOINT", _lowkeyVaultContainer.GetAuthTokenUrl(), envVarTarget);
			Environment.SetEnvironmentVariable("IDENTITY_HEADER", "header", envVarTarget);
			return new DefaultAzureCredential();
		}
	}

	[UsedImplicitly]
	public sealed class NoopCredentialConfiguration : LowkeyVaultContainerTest
	{
		protected override TokenCredential GetTokenCredential() => new NoopCredential();

		private sealed class NoopCredential : TokenCredential
		{
			public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) => new("noop", DateTimeOffset.UtcNow.AddHours(1));

			public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) => new(GetToken(requestContext, cancellationToken));
		}
	}
}
