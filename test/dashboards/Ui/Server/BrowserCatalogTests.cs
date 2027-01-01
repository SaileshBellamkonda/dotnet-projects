// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui;

namespace GoldBull.Dashboards.Ui.Server.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BrowserCatalogTests : CatalogBehaviourTests
{
	private protected override IDashboardCatalog CatalogOf(string user) => new HttpDashboardCatalog(Host.Client(user, antiForgery: false));
}
