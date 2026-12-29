// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.K3s;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="K3sContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class K3sContainer(K3sConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Kubeconfig.
	/// </summary>
	/// <returns>Task that completes when the Kubeconfig has been read.</returns>
	public async Task<string> GetKubeconfigAsync()
	{
		byte[] kubeconfigBytes = await ReadFileAsync("/etc/rancher/k3s/k3s.yaml")
			.ConfigureAwait(false);

		string kubeconfig = Encoding.Default.GetString(kubeconfigBytes);

		string server = new UriBuilder(Uri.UriSchemeHttps, Hostname, GetMappedPublicPort(K3sBuilder.KUBE_SECURE_PORT)).ToString();

		return RegexPatterns.KubeconfigServer().Replace(kubeconfig, "server: " + server);
	}
}
