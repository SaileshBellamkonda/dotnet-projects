// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// PostgreSQL implementation of <see cref="IWorkflowStateStore"/>: the durable "what happened" record for
/// workflow instances, with no queue or lease awareness.
/// </summary>
/// <remarks>
/// <para>
/// Not <see langword="sealed"/> — <see cref="PostgreSqlWorkflowStore"/> extends this class to add
/// <see cref="IWorkflowMessageTransport"/>, <see cref="IWorkflowStore"/>'s atomic write path, and lifecycle.
/// This class alone is a real, self-contained state-only store: every method here is a read, or the one
/// delete-shaped operation (<see cref="IWorkflowStateStore.PurgeInstancesAsync"/>), never touching
/// <c>WORKFLOW.MESSAGES</c>, <c>WORKFLOW.STEP_MESSAGES</c>, or any lease column.
/// </para>
/// <para>
/// <see cref="IWorkflowEntityStore"/> is implemented in the <c>.Entities.cs</c> partial, over
/// <c>FN_GET_ENTITY</c>, <c>FN_QUERY_ENTITIES</c> and <c>FN_LIST_ENTITIES_FOR_CLEANUP</c>. Those queries are
/// separate from the entity <em>routing</em> (the <c>IS_ENTITY</c> column, the two partial claim indexes, the
/// per-kind notification channel), which belongs to the claim path rather than to this state-only store.
/// </para>
/// <para>
/// <see cref="IWorkflowInsightsStore"/> is implemented in the <c>.Insights.cs</c> partial: the counts and paged reads
/// a monitoring view needs.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection (directly, and as the base of PostgreSqlWorkflowStore), so it is not actually unused.")]
internal partial class PostgreSqlWorkflowStateStore
{
	private readonly NpgsqlDataSource _dataSource;
	private readonly IOptions<PostgreSqlWorkflowStoreOptions> _options;
	private readonly ILogger _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="PostgreSqlWorkflowStateStore"/> class.
	/// </summary>
	/// <param name="dataSource">The <see cref="NpgsqlDataSource"/> for database connections.</param>
	/// <param name="options">The store's configuration options.</param>
	/// <param name="logger">The logger. A subclass passes its own <c>ILogger&lt;TDerived&gt;</c> so log entries carry the derived type's category.</param>
	/// <param name="meterFactory">
	/// Optional factory for creating this instance's telemetry meter. <see langword="null"/> (the default) falls
	/// back to the shared <see cref="WorkflowInfrastructureMeter.Instance"/> — see <see cref="StoreMetrics"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="dataSource"/>, <paramref name="options"/>, or <paramref name="logger"/> is <see langword="null"/>.</exception>
	public PostgreSqlWorkflowStateStore(NpgsqlDataSource dataSource, IOptions<PostgreSqlWorkflowStoreOptions> options, ILogger logger, IMeterFactory? meterFactory = null)
	{
		ArgumentNullException.ThrowIfNull(dataSource);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(logger);

		_dataSource = dataSource;
		_options = options;
		_logger = logger;
		Metrics = new StoreMetrics(meterFactory);
	}

	/// <summary>
	/// Gets the <see cref="NpgsqlDataSource"/> used for all database connections.
	/// </summary>
	protected NpgsqlDataSource DataSource => _dataSource;

	/// <summary>
	/// Gets the store's configured options.
	/// </summary>
	protected PostgreSqlWorkflowStoreOptions Options => _options.Value;

	/// <summary>
	/// Gets the name of the hub this store instance is bound to.
	/// </summary>
	public string HubName => _options.Value.HubName;

	/// <summary>
	/// Gets the logger passed to this instance.
	/// </summary>
	protected ILogger Logger => _logger;

	/// <summary>
	/// Gets this instance's telemetry instrument set.
	/// </summary>
	protected StoreMetrics Metrics { get; }

	/// <summary>
	/// Serializes a tag dictionary to a JSON object string, or <see langword="null"/> when empty (meaning "no tag filter").
	/// </summary>
	/// <param name="tags">The tags to serialize.</param>
	/// <returns>The serialized JSON, or <see langword="null"/>.</returns>
	private protected static string? SerializeTags(IDictionary<string, string> tags) =>
		tags.Count > 0 ? JsonSerializer.Serialize(new Dictionary<string, string>(tags), WorkflowJsonSerializerContext.Default.DictionaryStringString) : null;

	/// <summary>
	/// Deserializes a JSONB tags column into a tag dictionary.
	/// </summary>
	/// <param name="json">The raw JSON text, or <see langword="null"/>.</param>
	/// <returns>The deserialized tags, or an empty dictionary when <paramref name="json"/> is <see langword="null"/> or empty.</returns>
	internal static Dictionary<string, string> DeserializeTags(string? json) =>
		string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize(json, WorkflowJsonSerializerContext.Default.DictionaryStringString) ?? [];

	/// <summary>
	/// Encodes a keyset pagination cursor as an opaque, base64url continuation token.
	/// </summary>
	/// <param name="executionCreatedAt">The last returned row's execution creation time.</param>
	/// <param name="instanceId">The last returned row's instance ID.</param>
	/// <param name="descending">Whether the page was read newest first.</param>
	/// <param name="executionId">The last returned row's execution ID, for a list in which one instance can appear twice; otherwise <see langword="null"/>.</param>
	/// <returns>The encoded token.</returns>
	private protected static string EncodeContinuationToken(DateTime executionCreatedAt, string instanceId, bool descending, string? executionId = null)
	{
		string json = JsonSerializer.Serialize(new ContinuationTokenPayload(executionCreatedAt, instanceId, descending, executionId), WorkflowJsonSerializerContext.Default.ContinuationTokenPayload);
		return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
	}

	/// <summary>
	/// Decodes an opaque continuation token produced by <see cref="EncodeContinuationToken"/>.
	/// </summary>
	/// <param name="token">The token to decode, or <see langword="null"/> for the first page.</param>
	/// <returns>The decoded cursor, or <see langword="null"/> when <paramref name="token"/> is <see langword="null"/> or empty.</returns>
	/// <exception cref="WorkflowStoreException">The token is not one this provider issued.</exception>
	/// <remarks>
	/// A token arrives from outside the process — a paging client, a URL, an operator retyping one — so a mangled
	/// value is an ordinary input error rather than a bug, and is reported as the SPI's own exception type.
	/// <para>
	/// Two failure modes, not one, because this token carries a JSON body rather than a bare string like the entity
	/// query's does: the base64 layer raises <see cref="FormatException"/>, and a token that survives base64 but
	/// decodes to something that is not this payload raises <see cref="JsonException"/> — including the
	/// <c>null</c> literal, which cannot become a value type.
	/// </para>
	/// </remarks>
	private protected static ContinuationTokenPayload? DecodeContinuationToken(string? token)
	{
		if (string.IsNullOrEmpty(token))
		{
			return null;
		}

		try
		{
			string base64 = token.Replace('-', '+').Replace('_', '/');
			base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
			string json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(base64));
			ContinuationTokenPayload payload = JsonSerializer.Deserialize(json, WorkflowJsonSerializerContext.Default.ContinuationTokenPayload);

			// Deserialization alone does not decide this. Well-formed JSON of the wrong shape leaves every member at
			// its default, which reads as "no cursor" and quietly serves page one — so a paging client following a
			// corrupted token loops forever instead of being told. The encoder never emits an empty instance id.
			if (string.IsNullOrEmpty(payload.InstanceId))
			{
				throw new WorkflowStoreException("The workflow continuation token is not valid.");
			}

			return payload;
		}
		catch (Exception exception) when (exception is FormatException or JsonException)
		{
			throw new WorkflowStoreException("The workflow continuation token is not valid.", exception);
		}
	}

	/// <summary>
	/// Reads a nullable text column by name.
	/// </summary>
	/// <param name="record">The current row.</param>
	/// <param name="columnName">The column to read.</param>
	/// <returns>The column's value, or <see langword="null"/> when it is SQL <c>NULL</c>.</returns>
	private static async Task<string?> ReadNullableStringAsync(IPostgreSqlRecord record, string columnName)
	{
		int ordinal = record.GetOrdinal(columnName);
		return await record.IsDBNullAsync(ordinal, CancellationToken.None).ConfigureAwait(false)
			? null
			: record.GetFieldValue<string>(ordinal);
	}

	/// <summary>
	/// Reads a nullable text-array column by name.
	/// </summary>
	/// <param name="record">The current row.</param>
	/// <param name="columnName">The column to read.</param>
	/// <returns>The column's values, or <see langword="null"/> when it is SQL <c>NULL</c> — which an empty array is not.</returns>
	private static async Task<string[]?> ReadNullableStringArrayAsync(IPostgreSqlRecord record, string columnName)
	{
		int ordinal = record.GetOrdinal(columnName);
		return await record.IsDBNullAsync(ordinal, CancellationToken.None).ConfigureAwait(false)
			? null
			: record.GetFieldValue<string[]>(ordinal);
	}
}
