// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL.Internal;

/// <summary>The settings a host registered the store with.</summary>
/// <param name="Tenant">The tenant of the application.</param>
/// <param name="KeptRevisions">How many revisions are kept.</param>
/// <param name="DataSourceServiceKey">The key of the data source, or <see langword="null"/>.</param>
internal sealed record DashboardStoreRegistration(string Tenant, int KeptRevisions, string? DataSourceServiceKey);
