// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Provides extension methods for <see cref="IServiceNowTableApiClient"/> to simplify ServiceNow table field retrieval.
/// </summary>
/// <remarks>
/// <para>
/// This class extends <see cref="IServiceNowTableApiClient"/> with helpers that traverse the ServiceNow
/// table inheritance hierarchy to collect all field names, including those inherited from super classes.
/// Results are cached per client instance and table name to avoid redundant API calls across repeated invocations on the same client.
/// </para>
/// </remarks>
public static class ServiceNowTableApiClientExtensions
{
	// Field names per client instance, so clients of different ServiceNow instances never see each other's lists and a cache lives exactly as long as its client.
	// Each approach has its own key: the keys of one row and the dictionary of the table can differ, and whichever ran first must not decide for the other.
	private static readonly ConditionalWeakTable<IServiceNowTableApiClient, ConcurrentDictionary<string, ReadOnlyCollection<string>>> _tableFieldNamesCache = new();

	private const string ALTERNATE_KEY_PREFIX = "row:";

	private const string DICTIONARY_KEY_PREFIX = "dictionary:";

	// The cache of one client; created on first use.
	private static ConcurrentDictionary<string, ReadOnlyCollection<string>> CacheOf(IServiceNowTableApiClient client)
		=> _tableFieldNamesCache.GetValue(client, static _ => new ConcurrentDictionary<string, ReadOnlyCollection<string>>(StringComparer.OrdinalIgnoreCase));

	// Alternate approach to get field names by querying the table with a limit of 1 and retrieving the field names from the response.
	// This approach is useful in scenarios where access to sys_db_object or sys_dictionary tables is restricted.
	/// <summary>
	/// Retrieves field names for the specified ServiceNow table by querying a single record and extracting field names from the response metadata.
	/// </summary>
	/// <param name="client">The <see cref="IServiceNowTableApiClient"/> instance used to make API calls.</param>
	/// <param name="tableName">The name of the ServiceNow table whose field names are to be retrieved.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns a read-only <see cref="IEnumerable{T}"/> of field name strings for the specified table.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="tableName"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="client"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the ServiceNow API fails to return data for the specified table or if no field names can be extracted from the response.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via <paramref name="cancellationToken"/>.
	/// </para>
	/// <para>
	/// Field names are cached after the first successful retrieval, per client instance and table name; the two retrieval approaches of this class cache separately.
	/// Subsequent calls on the same client for the same table return the cached, read-only result without issuing additional API calls. The cache never expires: it lives as long as the client.
	/// </para>
	/// <para>
	/// The method queries the specified table with a limit of 1 record and retrieves field names from the keys of the returned record.
	/// Empty or whitespace field names are excluded from the results.
	/// </para>
	/// </remarks>
	public static async Task<IEnumerable<string>> GetFieldsNamesAlternateAsync(this IServiceNowTableApiClient client, string tableName, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
		ArgumentNullException.ThrowIfNull(client);

		// Check if the field names for the requested table are already cached for this client, if so return them
		ConcurrentDictionary<string, ReadOnlyCollection<string>> cache = CacheOf(client);
		string cacheKey = ALTERNATE_KEY_PREFIX + tableName;
		if (cache.TryGetValue(cacheKey, out ReadOnlyCollection<string>? cachedFieldNames))
		{
			return cachedFieldNames;
		}

		// Query the table with a limit of 1 to get the field names from the response metadata
		ApiResponse<IEnumerable<Dictionary<string, string>>> tableData = await client.GetAsync<Dictionary<string, string>>(tableName, new ServiceNowParmsExtended
		{
			Limit = 1,
			DisplayValuePreference = ServiceNowEnums.DisplayValuePreference.False,
			ExcludeReferenceLink = true
		}, cancellationToken).ConfigureAwait(false);

		if (!tableData.IsSuccessful || tableData.Content?.Any() != true)
		{
			throw new InvalidOperationException($"Failed to retrieve data for table '{tableName}'.");
		}

		// Extract field names from the response metadata
		List<string> fieldNames = tableData.Content.FirstOrDefault()?.Keys.Where(k => !string.IsNullOrWhiteSpace(k)).ToList() ?? [];

		if (fieldNames.Count == 0)
		{
			throw new InvalidOperationException($"No field names found for table '{tableName}'.");
		}

		return cache.GetOrAdd(cacheKey, fieldNames.AsReadOnly());
	}

	/// <summary>
	/// Retrieves all field names for the specified ServiceNow table, including fields inherited from super classes.
	/// </summary>
	/// <param name="client">The <see cref="IServiceNowTableApiClient"/> instance used to make API calls.</param>
	/// <param name="tableName">The name of the ServiceNow table whose field names are to be retrieved.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns a read-only <see cref="IEnumerable{T}"/> of field name strings for the specified table and all its ancestors.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="tableName"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="client"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the ServiceNow API fails to return metadata for the specified table.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via <paramref name="cancellationToken"/>.
	/// </para>
	/// <para>
	/// Field names are cached after the first successful retrieval, per client instance and table name; the two retrieval approaches of this class cache separately.
	/// Subsequent calls on the same client for the same table return the cached, read-only result without issuing additional API calls. The cache never expires: it lives as long as the client.
	/// </para>
	/// <para>
	/// The method queries the <c>sys_db_object</c> table to resolve the table's <c>sys_id</c>, then recursively
	/// walks the super class chain via <c>sys_dictionary</c> to collect inherited field names.
	/// </para>
	/// </remarks>
	public static async Task<IEnumerable<string>> GetFieldsNamesAsync(this IServiceNowTableApiClient client, string tableName, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
		ArgumentNullException.ThrowIfNull(client);

		// Check if the field names for the requested table are already cached for this client, if so return them
		ConcurrentDictionary<string, ReadOnlyCollection<string>> cache = CacheOf(client);
		string cacheKey = DICTIONARY_KEY_PREFIX + tableName;
		if (cache.TryGetValue(cacheKey, out ReadOnlyCollection<string>? cachedFieldNames))
		{
			return cachedFieldNames;
		}

		// Get provided table name's metadata to find its sys_id, this ensures the table exists and we have the correct sys_id for it
		ApiResponse<IEnumerable<Dictionary<string, string>>> tableObjectData = await client.GetAsync<Dictionary<string, string>>("sys_db_object", new ServiceNowParmsExtended($"name={tableName}")
		{
			Limit = 1,
			DisplayValuePreference = ServiceNowEnums.DisplayValuePreference.False,
			ExcludeReferenceLink = true,
			Fields = ["sys_id"]
		}, cancellationToken).ConfigureAwait(false);

		if (!tableObjectData.IsSuccessful || tableObjectData.Content?.Any() != true)
		{
			throw new InvalidOperationException($"Failed to retrieve metadata for table '{tableName}'.");
		}

		string sysId = tableObjectData.Content.First()["sys_id"];
		List<string> fieldNames = await client.GetFieldsNamesFromSuperClassAsync(sysId, cancellationToken).ConfigureAwait(false);

		return cache.GetOrAdd(cacheKey, fieldNames.AsReadOnly());
	}

	/// <summary>
	/// Recursively collects field names for a table identified by its <c>sys_id</c> and all ancestor tables.
	/// </summary>
	/// <param name="client">The <see cref="IServiceNowTableApiClient"/> instance used to make API calls.</param>
	/// <param name="superClassSysId">The <c>sys_id</c> of the table whose fields and ancestor fields are to be retrieved.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns a <see cref="List{T}"/> of field name strings for the given table and all its ancestors.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when the ServiceNow API fails to return field definitions for a table in the hierarchy.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via <paramref name="cancellationToken"/>.
	/// </para>
	/// <para>
	/// The method queries <c>sys_db_object</c> to resolve the table name and its super class reference, then
	/// queries <c>sys_dictionary</c> for the table's own field elements. It continues recursively up the
	/// inheritance chain until no further super class is found. Empty or whitespace element values are excluded.
	/// </para>
	/// </remarks>
	private static async Task<List<string>> GetFieldsNamesFromSuperClassAsync(this IServiceNowTableApiClient client, string superClassSysId, CancellationToken cancellationToken = default)
	{
		List<string> fieldNames = [];

		// Get table metadata for superclass to find its name and super class
		ApiResponse<Dictionary<string, string>> superClassFields = await client.GetAsync<Dictionary<string, string>>("sys_db_object", superClassSysId, new ServiceNowParms
		{
			DisplayValuePreference = ServiceNowEnums.DisplayValuePreference.False,
			ExcludeReferenceLink = true,
			Fields = ["name", "super_class"]
		}, cancellationToken).ConfigureAwait(false);

		// If the superclass has a name, get its fields and recursively check for its superclass until there are no more superclasses
		if (superClassFields.IsSuccessful
			&& superClassFields.Content != null
			&& superClassFields.Content.TryGetValue("name", out string? superClassName)
			&& !string.IsNullOrWhiteSpace(superClassName))
		{
			// using the superclass name, get all its fields
			ApiResponse<IEnumerable<Dictionary<string, string>>> fieldsData = await client.GetAsync<Dictionary<string, string>>("sys_dictionary", new ServiceNowParmsExtended($"name={superClassName}")
			{
				DisplayValuePreference = ServiceNowEnums.DisplayValuePreference.False,
				ExcludeReferenceLink = true,
				Fields = ["element"]
			}, cancellationToken).ConfigureAwait(false);

			if (!fieldsData.IsSuccessful || fieldsData.Content == null)
			{
				throw new InvalidOperationException($"Failed to retrieve fields for table '{superClassName}'.");
			}

			// Add the field names to the list, ensuring we only add non-empty field names
			fieldNames.AddRange(fieldsData.Content.Select(f => f["element"]).Where(e => !string.IsNullOrWhiteSpace(e)));

			// Recursively check for the next superclass if it exists
			if (superClassFields.Content.TryGetValue("super_class", out string? nextSuperClass) && !string.IsNullOrWhiteSpace(nextSuperClass))
			{
				fieldNames.AddRange(await client.GetFieldsNamesFromSuperClassAsync(nextSuperClass, cancellationToken).ConfigureAwait(false));
			}
		}

		return fieldNames;
	}
}
