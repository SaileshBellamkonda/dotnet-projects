// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.K3s;

public sealed class K3sContainerTest : IAsyncLifetime
{
	private readonly K3sContainer _k3sConainter = new K3sBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _k3sConainter.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _k3sConainter.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task CreateNamespaceReturnsHttpStatusCodeCreated()
	{
		// Given
		using MemoryStream kubeconfigStream = new MemoryStream();

		V1Namespace kubernetesNamespace = new V1Namespace();
		kubernetesNamespace.Metadata = new V1ObjectMeta();
		kubernetesNamespace.Metadata.Name = Guid.NewGuid().ToString("D");

		string kubeconfig = await _k3sConainter.GetKubeconfigAsync()
			.ConfigureAwait(true);

		await kubeconfigStream.WriteAsync(Encoding.Default.GetBytes(kubeconfig), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		KubernetesClientConfiguration clientConfiguration = await KubernetesClientConfiguration.BuildConfigFromConfigFileAsync(kubeconfigStream)
			.ConfigureAwait(true);

		using Kubernetes client = new Kubernetes(clientConfiguration);

		// When
		using HttpOperationResponse<V1Namespace> response = await client.CoreV1.CreateNamespaceWithHttpMessagesAsync(kubernetesNamespace, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.Created, response.Response.StatusCode);
	}
}
