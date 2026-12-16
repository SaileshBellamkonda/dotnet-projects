// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

public partial interface IServiceNowTableApiClient
{
	#region Legacy Methods

	/// <summary>
	/// Retrieves multiple records from a specified ServiceNow table with optional query parameters (legacy method).
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table to query.</param>
	/// <param name="queryString">The encoded query string for filtering records.</param>
	/// <param name="limit">The maximum number of records to return.</param>
	/// <param name="offset">The number of records to skip before starting to return results.</param>
	/// <param name="noCount">If <see langword="true"/>, suppresses the total record count in the response.</param>
	/// <param name="queryCategory">The query category for advanced filtering.</param>
	/// <param name="suppressPaginationHeader">If <see langword="true"/>, suppresses pagination headers in the response.</param>
	/// <param name="query">Additional query parameters for formatting and field selection.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> containing the query results.</returns>
	/// <remarks>Provided for backward compatibility with legacy ServiceNow API usage patterns.</remarks>
	[Get("/api/now/{api_version}/table/{table_name}")]
	Task<ApiResponse<ServiceNowTableQueryResult>> GetRecordsAsync(
		[AliasAs("table_name")] string tableName,
		[Query][AliasAs("sysparm_query")] string queryString,
		[Query][AliasAs("sysparm_limit")] int? limit = null,
		[Query][AliasAs("sysparm_offset")] int? offset = null,
		[Query][AliasAs("sysparm_no_count")] bool? noCount = null,
		[Query][AliasAs("sysparm_query_category")] string? queryCategory = null,
		[Query][AliasAs("sysparm_suppress_pagination_header")] bool? suppressPaginationHeader = null,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		[AliasAs("api_version")] string apiVersion = "v2",
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a new record in the specified ServiceNow table (legacy method).
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table where the record will be created.</param>
	/// <param name="record">The record data to create, represented as key-value pairs.</param>
	/// <param name="query">Optional query parameters for response formatting.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> containing the created record.</returns>
	/// <remarks>Provided for backward compatibility with legacy ServiceNow API usage patterns.</remarks>
	[Post("/api/now/{api_version}/table/{table_name}")]
	Task<ApiResponse<ServiceNowTableRecordResult>> CreateRecordAsync(
		[AliasAs("table_name")] string tableName,
		[Body] IDictionary<string, object> record,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		[AliasAs("api_version")] string apiVersion = "v2",
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves a single record from a ServiceNow table by its system ID (legacy method).
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The unique system ID of the record to retrieve.</param>
	/// <param name="query">Optional query parameters for field selection and formatting.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> containing the requested record.</returns>
	/// <remarks>Provided for backward compatibility with legacy ServiceNow API usage patterns.</remarks>
	[Get("/api/now/{api_version}/table/{table_name}/{sys_id}")]
	Task<ApiResponse<ServiceNowTableRecordResult>> GetRecordByIdAsync(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		[AliasAs("api_version")] string apiVersion = "v2",
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Updates an existing record in the specified ServiceNow table (legacy method).
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table containing the record to update.</param>
	/// <param name="sysId">The unique system ID of the record to update.</param>
	/// <param name="record">The updated record data, represented as key-value pairs.</param>
	/// <param name="query">Optional query parameters for response formatting.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> containing the updated record.</returns>
	/// <remarks>Provided for backward compatibility with legacy ServiceNow API usage patterns.</remarks>
	[Patch("/api/now/{api_version}/table/{table_name}/{sys_id}")]
	Task<ApiResponse<ServiceNowTableRecordResult>> UpdateRecordAsync(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[Body] IDictionary<string, object> record,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		[AliasAs("api_version")] string apiVersion = "v2",
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Replaces an existing record in the specified ServiceNow table (legacy method).
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table containing the record to replace.</param>
	/// <param name="sysId">The unique system ID of the record to replace.</param>
	/// <param name="record">The new record data, represented as key-value pairs.</param>
	/// <param name="query">Optional query parameters for response formatting.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> containing the replaced record.</returns>
	/// <remarks>Provided for backward compatibility with legacy ServiceNow API usage patterns.</remarks>
	[Put("/api/now/{api_version}/table/{table_name}/{sys_id}")]
	Task<ApiResponse<ServiceNowTableRecordResult>> ReplaceRecordAsync(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[Body] IDictionary<string, object> record,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		[AliasAs("api_version")] string apiVersion = "v2",
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes a record from the specified ServiceNow table (legacy method).
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table containing the record to delete.</param>
	/// <param name="sysId">The unique system ID of the record to delete.</param>
	/// <param name="queryNoDomain">If <see langword="true"/>, disables domain separation in the delete query.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> containing the delete result.</returns>
	/// <remarks>Provided for backward compatibility with legacy ServiceNow API usage patterns.</remarks>
	[Delete("/api/now/{api_version}/table/{table_name}/{sys_id}")]
	Task<ApiResponse<ServiceNowTableRecordResult>> DeleteRecordAsync(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[Query][AliasAs("sysparm_query_no_domain")] bool? queryNoDomain = false,
		[AliasAs("api_version")] string apiVersion = "v2",
		CancellationToken cancellationToken = default);

	#endregion Legacy Methods
}
