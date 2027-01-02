// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest.Published;

/// <summary>Stops the start of a worker that could not run published connectors, before any worker takes work.</summary>
internal sealed class RestPublishedStartupCheck(IServiceProvider provider, string? serviceKey, IServiceProviderIsService? services = null) : IHostedLifecycleService
{
	public static IWorkflowStore Store(IServiceProvider provider, string? serviceKey)
		=> serviceKey is null ? provider.GetRequiredService<IWorkflowStore>() : provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey);

	public Task StartingAsync(CancellationToken cancellationToken)
	{
		if (services?.IsService(typeof(IConnectionHttpClientProvider)) == false)
		{
			throw new InvalidOperationException("AddRestPublishedConnectors needs the connection services: call AddConnections.");
		}

		IWorkflowStore store = Store(provider, serviceKey);
		return store is IWorkflowConnectorStore
			? Task.CompletedTask
			: throw new InvalidOperationException(
				$"AddRestPublishedConnectors needs a store that implements {nameof(IWorkflowConnectorStore)}: {store.GetType().Name} does not, so no published connector could be read.");
	}

	public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
