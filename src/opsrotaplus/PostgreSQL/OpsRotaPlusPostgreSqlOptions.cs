// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// The settings of the PostgreSQL rota store, set with the <c>configure</c> parameter of
/// <see cref="OpsRotaPlusPostgreSQLServiceCollectionExtensions.AddOpsRotaPlusPostgreSQL"/>.
/// </summary>
public sealed class OpsRotaPlusPostgreSqlOptions
{
	/// <summary>Gets or sets the most rows an active-list query returns.</summary>
	/// <value>At least 1; 100000 by default. A value below 1 fails the start of the host.</value>
	/// <remarks>
	/// <para>
	/// The lists are not paged: a query that finds more active rows throws <see cref="InvalidOperationException"/> and returns
	/// no partial list.
	/// </para>
	/// </remarks>
	public int MaxActiveRows { get; set; } = 100_000;
}
