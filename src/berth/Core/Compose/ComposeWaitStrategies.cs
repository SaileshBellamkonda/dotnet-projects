#nullable enable

using System;
using System.Threading.Tasks;

using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;

namespace GoldBull.Berth.Compose;

/// <summary>
/// Waits until the engine reports a container as healthy, however many checks the health check of compose allows.
/// </summary>
internal sealed class UntilComposeServiceIsHealthy : IWaitUntil
{
	/// <inheritdoc />
	public Task<bool> UntilAsync(IContainer container)
	{
		ArgumentNullException.ThrowIfNull(container);

		return container.Health switch
		{
			TestcontainersHealthStatus.Healthy => Task.FromResult(true),
			TestcontainersHealthStatus.Starting => Task.FromResult(false),
			TestcontainersHealthStatus.Unhealthy => throw new InvalidOperationException("The health check of the container fails."),
			_ => throw new InvalidOperationException("A service waits until the container is healthy, which has no health check."),
		};
	}
}

/// <summary>
/// Waits until a container has ended.
/// </summary>
internal sealed class UntilComposeServiceHasEnded : IWaitUntil
{
	/// <inheritdoc />
	public Task<bool> UntilAsync(IContainer container)
	{
		ArgumentNullException.ThrowIfNull(container);

		return Task.FromResult(container.State == TestcontainersStates.Exited);
	}
}
