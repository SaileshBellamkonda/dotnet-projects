// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Threading.Tasks;

	using GoldBull.Berth.Containers;

	internal class UntilContainerIsRunning : IWaitUntil
	{
		private const TestcontainersStates ContainerHasBeenRunningStates = TestcontainersStates.Running | TestcontainersStates.Exited;

		public Task<bool> UntilAsync(IContainer container)
		{
			return Task.FromResult(ContainerHasBeenRunningStates.HasFlag(container.State));
		}
	}
}
