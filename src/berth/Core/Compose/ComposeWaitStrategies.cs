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
			ContainerHealthStatus.Healthy => Task.FromResult(true),
			ContainerHealthStatus.Starting => Task.FromResult(false),
			ContainerHealthStatus.Unhealthy => throw new InvalidOperationException("The health check of the container fails."),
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

		return Task.FromResult(container.State == ContainerStates.Exited);
	}
}
