// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Dashboards.PostgreSQL.Internal;

/// <summary>Stops the host when the dashboard store cannot be used.</summary>
/// <param name="services">The services of the host.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the service provider.")]
internal sealed class DashboardStoreStartCheck(IServiceProvider services) : IHostedLifecycleService
{
	/// <inheritdoc />
	public Task StartingAsync(CancellationToken cancellationToken) =>
		services.GetRequiredService<IDashboardStore>() is PostgreSqlDashboardStore store
			? store.CheckAsync(cancellationToken)
			: throw new InvalidOperationException(
				$"Another {nameof(IDashboardStore)} is registered after the PostgreSQL dashboard store. Register one dashboard store only.");

	/// <inheritdoc />
	public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc />
	public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc />
	public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc />
	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc />
	public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
