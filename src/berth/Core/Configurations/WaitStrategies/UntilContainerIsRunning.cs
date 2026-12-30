// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.WaitStrategies;

internal class UntilContainerIsRunning : IWaitUntil
{
	private const ContainerStates CONTAINER_HAS_BEEN_RUNNING_STATES = ContainerStates.Running | ContainerStates.Exited;

	public Task<bool> UntilAsync(IContainer container) => Task.FromResult(CONTAINER_HAS_BEEN_RUNNING_STATES.HasFlag(container.State));
}
