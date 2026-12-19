// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Data operations implementation for OpsRotaPlus providing CRUD methods for users, groups, shift rosters, and automation rules.
/// </summary>
/// <param name="dataSource">
/// The <see cref="NpgsqlDataSource"/> for database connections. A plain data source is enough: the escalation action,
/// notification type and automation tool columns are text, read and written as the label strings, and the JSONB columns
/// map to <see cref="JsonNode"/>, which Npgsql reads and writes without <c>EnableDynamicJson</c>.
/// </param>
/// <param name="logger">The <see cref="ILogger{OpsRotaPlusDataOperations}"/> for logging.</param>
/// <param name="options">The settings of the store, or <see langword="null"/> for the defaults.</param>
/// <remarks>
/// Encapsulates PostgreSQL data access for OpsRotaPlus entities. All methods are asynchronous and support <see cref="CancellationToken"/>.
/// </remarks>
/// <seealso cref="IOpsRotaPlusDataOperations"/>
/// <seealso cref="NpgsqlDataSource"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusDataOperations, so it is not actually unused.")]
internal sealed partial class OpsRotaPlusDataOperations(
	NpgsqlDataSource dataSource,
	ILogger<OpsRotaPlusDataOperations>? logger,
	OpsRotaPlusPostgreSqlOptions? options = null
	) : IOpsRotaPlusDataOperations
{
	#region Fields
	/// <summary>
	/// In-memory cache of the active automation rules that <see cref="GetActiveAutomationRulesCachedAsync"/> populates
	/// and every automation-rule mutator invalidates on a successful write.
	/// </summary>
	/// <remarks>
	/// Scoped to this instance so that each keyed (per-tenant) registration maintains an isolated cache;
	/// cached data is never served across different <see cref="NpgsqlDataSource"/> instances. It is local to this
	/// instance, so a change made through another node or process is not seen until the cached list expires.
	/// </remarks>
	private readonly AutomationRuleCache _cache = new(TimeProvider.System);
	#endregion Fields

	#region Properties
	/// <summary>
	/// Gets the most rows an active-list query returns before it fails instead. A test sets a small value.
	/// </summary>
	/// <value>The row cap of <see cref="OpsRotaPlusPostgreSqlOptions.MaxActiveRows"/>, read when the instance is created.</value>
	internal int MaxActiveRows { get; init; } = (options ?? new OpsRotaPlusPostgreSqlOptions()).MaxActiveRows;
	#endregion Properties

	#region ShiftRoster

	#endregion ShiftRoster

	#region EscalationMatrix

	#endregion EscalationMatrix
}
