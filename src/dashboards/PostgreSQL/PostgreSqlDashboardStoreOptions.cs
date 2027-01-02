// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Configures the PostgreSQL dashboard store.</summary>
public sealed class PostgreSqlDashboardStoreOptions
{
	/// <summary>Gets or sets the key that keeps the applications sharing a database apart.</summary>
	/// <value>1 to 128 characters. There is no default: two applications with one key see each other's dashboards.</value>
	public string Tenant { get; set; } = string.Empty;

	/// <summary>Gets or sets how many saved states of each dashboard are kept, the current one included.</summary>
	/// <value>1 to 1000; 20 by default.</value>
	public int KeptRevisions { get; set; } = 20;
}
