// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Server.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InProcessCatalogTests : CatalogBehaviourTests
{
	private protected override IDashboardCatalog CatalogOf(string user)
	{
		AsyncServiceScope scope = Host.Services.CreateAsyncScope();
		Keep(scope);
		// The accessor is shared by the flow of the test, so the user is fixed in the scope's provider at once.
		return new DashboardCatalog(
			scope.ServiceProvider.GetRequiredService<IDashboardStore>(),
			scope.ServiceProvider.GetRequiredService<IDashboardAuthorizer>(),
			new FixedPrincipal(new DashboardPrincipal(DashboardTestHost.ISSUER, user)),
			scope.ServiceProvider.GetRequiredService<DefinitionValidator>(),
			scope.ServiceProvider.GetRequiredService<DefinitionUpgrader>());
	}

	private sealed class FixedPrincipal(DashboardPrincipal principal) : IDashboardPrincipalProvider
	{
		public ValueTask<DashboardPrincipal?> GetPrincipalAsync(CancellationToken cancellationToken = default) => new(principal);
	}
}
