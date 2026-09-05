// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// HTTP client interface for ServiceNow REST API providing CRUD operations on table records and attachment management.
/// </summary>
/// <remarks>
/// <para>
/// Supports strongly-typed and dictionary-based operations with full ServiceNow API compatibility.
/// All methods are asynchronous with <see cref="CancellationToken"/> support.
/// </para>
/// <para>
/// ServiceNow wraps every Table API answer in a <c>{"result": ...}</c> envelope. The generic methods (<c>GetAsync&lt;TResp&gt;</c>, <c>QueryAsync&lt;TResp&gt;</c>, <c>CreateAsync</c>, <c>UpdateAsync</c>,
/// <c>ReplaceAsync</c> and <c>DeleteAsync</c>) return the unwrapped payload: the response transformer that the Table, Attachment and unified client registrations install removes the envelope, so
/// <c>TResp</c> models the record itself (or <c>IEnumerable&lt;TResp&gt;</c> for a list). The six legacy methods (<see cref="IServiceNowTableApiClient.GetRecordsAsync"/>,
/// <see cref="IServiceNowTableApiClient.CreateRecordAsync"/>, <see cref="IServiceNowTableApiClient.GetRecordByIdAsync"/>, <see cref="IServiceNowTableApiClient.UpdateRecordAsync"/>,
/// <see cref="IServiceNowTableApiClient.ReplaceRecordAsync"/> and <see cref="IServiceNowTableApiClient.DeleteRecordAsync"/>) are not unwrapped: their return types
/// (<see cref="ServiceNowTableQueryResult"/> and <see cref="ServiceNowTableRecordResult"/>) model the envelope themselves. The transformer tells a legacy method from its generic twin by method name,
/// because they share URL templates.
/// </para>
/// </remarks>
/// <seealso cref="ServiceNowParms"/>
/// <seealso cref="ServiceNowParmsExtended"/>
/// <seealso cref="IServiceNowAttachmentApiClient"/>
/// <seealso href="https://docs.servicenow.com/bundle/sandiego-application-development/page/integrate/inbound-rest/concept/c_TableAPI.html">ServiceNow Table API Documentation</seealso>
[Headers("Accept: application/json", "Content-Type: application/json")]
public interface IServiceNowTableApiClient
{
	/// <summary>
	/// Retrieves multiple records from a specified ServiceNow table using extended query parameters.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table to query.</param>
	/// <param name="query">Extended query parameters for filtering, pagination, and field selection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the matching records.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Uses the default ServiceNow API version (<c>/api/now/table/</c>).
	/// For large datasets, consider using <see cref="QueryAsync{TResp}(string, ServiceNowParmsExtended, string, CancellationToken)"/>.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Get("/api/now/table/{table_name}")]
	Task<ApiResponse<IEnumerable<TResp>>> GetAsync<TResp>(
		[AliasAs("table_name")] string tableName,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParmsExtended query,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Queries a ServiceNow table with automatic pagination, yielding records as an async stream.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table to query.</param>
	/// <param name="query">The extended query parameters for filtering and pagination.</param>
	/// <param name="apiVersion">An optional ServiceNow API version segment. When <see langword="null"/>, the default version is used.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>An <see cref="IAsyncEnumerable{T}"/> that yields each matching record.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="tableName"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="query"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Performs automatic pagination using offset-based pagination with consistent ordering (sys_created_on, number).
	/// Uses X-Total-Count header to control pagination; stops on first empty result if header is missing.
	/// </para>
	/// <para>Records are yielded as they become available for memory-efficient processing of large datasets.</para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public async IAsyncEnumerable<TResp> QueryAsync<TResp>(string tableName,
		ServiceNowParmsExtended query,
		string? apiVersion = null,
		[EnumeratorCancellation] CancellationToken cancellationToken = default)
		where TResp : class
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
		ArgumentNullException.ThrowIfNull(query);

		const string _orderBy = "ORDERBY";
		const string _sysCreatedOn = "sys_created_on";
		const string _number = "number";
		const string _orderByQueryRaw = $"{_orderBy}{_sysCreatedOn}^{_orderBy}{_number}";
		const string _orderByQuery = $"^{_orderByQueryRaw}";

		// Use do-while loop for paged queries
		int totalCount = 0;
		int offset = query.Offset ?? 0; // Start with provided offset or 0 if not set
		string queryStr = _orderByQueryRaw;
		if (!string.IsNullOrWhiteSpace(query.QueryString))
		{
			IEnumerable<string> filtered = query.QueryString
											.Split('^')
											.Where(a => !a.StartsWith(_orderBy, StringComparison.OrdinalIgnoreCase));
			queryStr = string.Join('^', filtered) + _orderByQuery;
		}

		do
		{
			cancellationToken.ThrowIfCancellationRequested();

			ServiceNowParmsExtended currentQuery = query.Clone();
			currentQuery.Offset = offset;
			currentQuery.QueryString = queryStr;

			using ApiResponse<IEnumerable<TResp>> currentResponse = apiVersion is null
				? await GetAsync<TResp>(tableName, currentQuery, cancellationToken).ConfigureAwait(false)
				: await GetAsync<TResp>(tableName, apiVersion, currentQuery, cancellationToken).ConfigureAwait(false);
			await currentResponse.EnsureSuccessfulAsync().ConfigureAwait(false);

			if (currentResponse.Content is not null)
			{
				foreach (TResp record in currentResponse.Content)
				{
					yield return record;
				}
				offset += currentResponse.Content.Count();
			}

			// Extract total record count from headers if available
			if (currentResponse.Headers?.TryGetValues("X-Total-Count", out IEnumerable<string>? totalCountHeaders) == true
				&& totalCountHeaders?.Any() == true
				&& int.TryParse(totalCountHeaders.First(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedTotalCount))
			{
				totalCount = parsedTotalCount;
			}

			if (totalCount == 0)
			{
				// If header is missing, break to avoid infinite loop
				break;
			}
		} while (offset < totalCount);
	}

	/// <summary>
	/// Retrieves multiple records from a specified ServiceNow table using a specific API version.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table to query.</param>
	/// <param name="query">Extended query parameters for filtering, pagination, and field selection.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the matching records.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Get("/api/now/{api_version}/table/{table_name}")]
	Task<ApiResponse<IEnumerable<TResp>>> GetAsync<TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("api_version")] string apiVersion,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParmsExtended query,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Retrieves a single record from a ServiceNow table by its system ID.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The unique system ID of the record to retrieve.</param>
	/// <param name="query">Optional query parameters for field selection and formatting.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the requested record.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Uses the default ServiceNow API version (<c>/api/now/table/</c>).
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Get("/api/now/table/{table_name}/{sys_id}")]
	Task<ApiResponse<TResp>> GetAsync<TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Retrieves a single record from a ServiceNow table by its system ID using a specific API version.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The unique system ID of the record to retrieve.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="query">Optional query parameters for field selection and formatting.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the requested record.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Get("/api/now/{api_version}/table/{table_name}/{sys_id}")]
	Task<ApiResponse<TResp>> GetAsync<TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[AliasAs("api_version")] string apiVersion,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Creates a new record in the specified ServiceNow table.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the record to create. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the created record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table where the record will be created.</param>
	/// <param name="record">The record data to create.</param>
	/// <param name="query">Optional query parameters for response formatting.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the created record.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Uses the default ServiceNow API version (<c>/api/now/table/</c>).
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Post("/api/now/table/{table_name}")]
	Task<ApiResponse<TResp>> CreateAsync<TReq, TResp>(
		[AliasAs("table_name")] string tableName,
		[Body] TReq record,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Creates a new record in the specified ServiceNow table using a specific API version.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the record to create. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the created record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table where the record will be created.</param>
	/// <param name="record">The record data to create.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="query">Optional query parameters for response formatting.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the created record.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Post("/api/now/{api_version}/table/{table_name}")]
	Task<ApiResponse<TResp>> CreateAsync<TReq, TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("api_version")] string apiVersion,
		[Body] TReq record,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Updates an existing record in the specified ServiceNow table using PATCH.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the record update. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the updated record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record to update.</param>
	/// <param name="sysId">The unique system ID of the record to update.</param>
	/// <param name="record">The updated record data.</param>
	/// <param name="query">Optional query parameters for response formatting.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the updated record.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Uses the default ServiceNow API version (<c>/api/now/table/</c>).
	/// Only the fields included in <paramref name="record"/> are modified; other fields retain their current values.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Patch("/api/now/table/{table_name}/{sys_id}")]
	Task<ApiResponse<TResp>> UpdateAsync<TReq, TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[Body] TReq record,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Updates an existing record in the specified ServiceNow table using PATCH and a specific API version.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the record update. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the updated record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record to update.</param>
	/// <param name="sysId">The unique system ID of the record to update.</param>
	/// <param name="record">The updated record data.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="query">Optional query parameters for response formatting.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the updated record.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Only the fields included in <paramref name="record"/> are modified; other fields retain their current values.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Patch("/api/now/{api_version}/table/{table_name}/{sys_id}")]
	Task<ApiResponse<TResp>> UpdateAsync<TReq, TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[AliasAs("api_version")] string apiVersion,
		[Body] TReq record,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Replaces an existing record in the specified ServiceNow table using PUT.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the new record data. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the replaced record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record to replace.</param>
	/// <param name="sysId">The unique system ID of the record to replace.</param>
	/// <param name="record">The new record data.</param>
	/// <param name="query">Optional query parameters for response formatting.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the replaced record.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Uses the default ServiceNow API version (<c>/api/now/table/</c>).
	/// All fields on the record are replaced; use <see cref="UpdateAsync{TReq, TResp}(string, string, TReq, ServiceNowParms, CancellationToken)"/> for partial updates.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Put("/api/now/table/{table_name}/{sys_id}")]
	Task<ApiResponse<TResp>> ReplaceAsync<TReq, TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[Body] TReq record,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Replaces an existing record in the specified ServiceNow table using PUT and a specific API version.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the new record data. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the replaced record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record to replace.</param>
	/// <param name="sysId">The unique system ID of the record to replace.</param>
	/// <param name="record">The new record data.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="query">Optional query parameters for response formatting.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the replaced record.
	/// </returns>
	/// <remarks>
	/// <para>
	/// All fields on the record are replaced; use <see cref="UpdateAsync{TReq, TResp}(string, string, string, TReq, ServiceNowParms, CancellationToken)"/> for partial updates.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Put("/api/now/{api_version}/table/{table_name}/{sys_id}")]
	Task<ApiResponse<TResp>> ReplaceAsync<TReq, TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[AliasAs("api_version")] string apiVersion,
		[Body] TReq record,
		[Query(CollectionFormat = CollectionFormat.Csv)] ServiceNowParms? query = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Deletes a record from the specified ServiceNow table.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing the delete result. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record to delete.</param>
	/// <param name="sysId">The unique system ID of the record to delete.</param>
	/// <param name="queryNoDomain">If <see langword="true"/>, disables domain separation in the delete query.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the delete result.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Uses the default ServiceNow API version (<c>/api/now/table/</c>).
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Delete("/api/now/table/{table_name}/{sys_id}")]
	Task<ApiResponse<TResp>> DeleteAsync<TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[Query][AliasAs("sysparm_query_no_domain")] bool? queryNoDomain = false,
		CancellationToken cancellationToken = default)
		where TResp : class;

	/// <summary>
	/// Deletes a record from the specified ServiceNow table using a specific API version.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing the delete result. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record to delete.</param>
	/// <param name="sysId">The unique system ID of the record to delete.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="queryNoDomain">If <see langword="true"/>, disables domain separation in the delete query.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> containing an <see cref="ApiResponse{T}"/> with the delete result.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Delete("/api/now/{api_version}/table/{table_name}/{sys_id}")]
	Task<ApiResponse<TResp>> DeleteAsync<TResp>(
		[AliasAs("table_name")] string tableName,
		[AliasAs("sys_id")] string sysId,
		[AliasAs("api_version")] string apiVersion,
		[Query][AliasAs("sysparm_query_no_domain")] bool? queryNoDomain = false,
		CancellationToken cancellationToken = default)
		where TResp : class;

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
