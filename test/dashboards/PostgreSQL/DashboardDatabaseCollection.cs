// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Shares one <see cref="DashboardDatabaseFixture"/> across the tests of the collection.</summary>
[CollectionDefinition(nameof(DashboardDatabaseCollection))]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "An xUnit collection definition is named for its collection.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class DashboardDatabaseCollection : ICollectionFixture<DashboardDatabaseFixture>;
