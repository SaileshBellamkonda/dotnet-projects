// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Modules.K3s;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>One k3s cluster for the tests of a class, or the reason why there is none.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class K3sFixture : IAsyncLifetime
{
	private const string IMAGE = "rancher/k3s:v1.31.4-k3s1";

	private K3sContainer? _container;

	public string? Unavailable { get; private set; }

	public string Kubeconfig { get; private set; } = string.Empty;

	/// <summary>Runs a shell command in the cluster's container, to set up what the steps did not make.</summary>
	public async Task<string> ShellAsync(string command)
	{
		GoldBull.ContainerRuntimes.ExecResult result = await _container!.ExecAsync(["sh", "-c", command], TestContext.Current.CancellationToken).ConfigureAwait(false);
		return result.Stdout + result.Stderr;
	}

	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			Unavailable = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		try
		{
			_container = new K3sBuilder(IMAGE).Build();
			await _container.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			Kubeconfig = await _container.GetKubeconfigAsync().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception.Message.Contains("privileged", StringComparison.OrdinalIgnoreCase))
		{
			Unavailable = "The engine refuses a privileged container: " + exception.Message;
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}
}
