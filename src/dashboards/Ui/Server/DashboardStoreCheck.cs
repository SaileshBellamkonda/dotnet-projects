// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Dashboards.Ui.Server;

// A host without a store fails when it starts, not at the first user's first click.
[SuppressMessage("Performance", "CA1812", Justification = "Created by the service provider.")]
internal sealed class DashboardStoreCheck(IServiceProviderIsService registrations) : IHostedService
{
	public Task StartAsync(CancellationToken cancellationToken)
		=> registrations.IsService(typeof(IDashboardStore))
			? Task.CompletedTask
			: throw new InvalidOperationException("No dashboard store is registered. Call AddPostgreSqlDashboardStore, or register an IDashboardStore, beside AddDashboardsServer.");

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
