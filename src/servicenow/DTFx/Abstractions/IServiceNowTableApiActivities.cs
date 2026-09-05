// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Provides a comprehensive, strongly-typed contract for ServiceNow Table API activities, enabling orchestrated CRUD operations on ServiceNow tables within Durable Task Framework (DTFx) workflows.
/// </summary>
/// <remarks>
/// <para>
/// This interface defines the full set of ServiceNow Table API operations for use in DTFx orchestrations, abstracting ServiceNow's REST API for robust, testable, and versioned integration.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>Supports advanced querying, creation, retrieval, update, replacement, and deletion of ServiceNow table records.</item>
///   <item>All methods are asynchronous, support cancellation, and allow for API versioning and custom query parameters.</item>
///   <item>Designed for idempotent, orchestration-safe activity implementations with strong DTO validation and error handling.</item>
///   <item>Integrates with DTFx activity patterns, supporting distributed, long-running, and resumable workflows.</item>
///   <item>Ensures strict contract validation, DTO versioning, and secure data handling for enterprise ITSM automation.</item>
///   <item>All methods are decorated for DTFx activity binding and support orchestration replay safety.</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>Automated ITSM processes such as incident, change, or request fulfillment with ServiceNow as the system of record.</item>
///   <item>Bulk data migration, synchronization, or reporting between ServiceNow and external platforms.</item>
///   <item>Custom workflow automation for enterprise service management, compliance, or audit scenarios.</item>
///   <item>Integration with other DTFx orchestrations for end-to-end business process automation.</item>
///   <item>Enabling testable, mockable ServiceNow integration for CI/CD and automated regression testing.</item>
/// </list>
/// </para>
/// <para>
/// Implementation and integration notes:
/// <list type="bullet">
///   <item>All methods must validate input DTOs and parameters for schema compliance, security, and nullability.</item>
///   <item>Implementations should use ServiceNow API best practices, including pagination, error handling, and rate limiting.</item>
///   <item>API versioning is supported via the <c>apiVersion</c> parameter of each activity to ensure forward compatibility with ServiceNow upgrades.</item>
///   <item>Activity methods should be idempotent and safe for replay within DTFx orchestrations.</item>
///   <item>All returned data should be sanitized and validated before use in downstream workflow steps.</item>
///   <item>Supports extension for custom ServiceNow tables and fields via dynamic dictionary payloads.</item>
///   <item>Integrates with DTFx activity base types and orchestration patterns for distributed workflows.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Example: querying ServiceNow incidents from a DTFx orchestration through the activity client
/// IServiceNowTableApiActivities tableApi = context.CreateClient&lt;IServiceNowTableApiActivities&gt;();
/// ServiceNowParmsExtended query = new() { QueryString = "active=true^priority=1" };
/// ActivityResponse&lt;IEnumerable&lt;Dictionary&lt;string, object&gt;&gt;&gt; response =
///     await tableApi.GetV2Async&lt;Dictionary&lt;string, object&gt;&gt;("incident", query).ConfigureAwait(true);
/// if (response.Code == ActivityCode.Success)
/// {
///     foreach (Dictionary&lt;string, object&gt; record in response.Data!)
///     {
///         // Process each incident record
///     }
/// }
/// </code>
/// </example>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API Documentation</seealso>
/// <seealso href="https://github.com/Azure/durabletask">Azure Durable Task Framework</seealso>
public interface IServiceNowTableApiActivities
{
	/// <summary>
	/// Queries records from a specified ServiceNow table using a strongly-typed response DTO and extended query parameters.
	/// </summary>
	/// <typeparam name="T">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table to query (e.g., <c>"incident"</c>).</param>
	/// <param name="query">Extended query parameters for filtering, pagination, and field selection. Must not be <see langword="null"/>.</param>
	/// <param name="apiVersion">The ServiceNow Table API version to use, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="ActivityResponse{T}"/> containing the queried records deserialized as <typeparamref name="T"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method supports strongly-typed response DTOs and the consolidated <see cref="ServiceNowParmsExtended"/> query model.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Activity(Name = "ServiceNow/TableApi/Query", Version = "V2")]
	Task<ActivityResponse<IEnumerable<T>>> GetV2Async<T>(
		string tableName,
		ServiceNowParmsExtended query,
		string? apiVersion = null,
		CancellationToken cancellationToken = default
		) where T : class;

	/// <summary>
	/// Creates a new record in the specified ServiceNow table using strongly-typed request and response DTOs.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the record to create. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the created record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table where the record will be created.</param>
	/// <param name="record">The strongly-typed record data to create. Must not be <see langword="null"/>.</param>
	/// <param name="query">Optional additional query parameters as a <see cref="ServiceNowParms"/> object.</param>
	/// <param name="apiVersion">The ServiceNow Table API version to use, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="ActivityResponse{T}"/> containing the created record deserialized as <typeparamref name="TResp"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method supports strongly-typed request and response DTOs.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Activity(Name = "ServiceNow/TableApi/Create", Version = "V2")]
	Task<ActivityResponse<TResp>> CreateV2Async<TReq, TResp>(
		string tableName,
		TReq record,
		ServiceNowParms? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default
		)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Retrieves a single record from a ServiceNow table by its unique sys_id using a strongly-typed response DTO.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table to query.</param>
	/// <param name="sysId">The unique sys_id of the record to retrieve.</param>
	/// <param name="query">Optional additional query parameters as a <see cref="ServiceNowParms"/> object.</param>
	/// <param name="apiVersion">The ServiceNow Table API version to use, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="ActivityResponse{T}"/> containing the record deserialized as <typeparamref name="TResp"/>, or a not-found response if the record does not exist.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method supports strongly-typed response DTOs.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Activity(Name = "ServiceNow/TableApi/GetById", Version = "V2")]
	Task<ActivityResponse<TResp>> GetV2Async<TResp>(
		string tableName,
		string sysId,
		ServiceNowParms? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default
		)
		where TResp : class;

	/// <summary>
	/// Updates fields of an existing record in a ServiceNow table by sys_id using strongly-typed request and response DTOs.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the record fields to update. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the updated record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The unique sys_id of the record to update.</param>
	/// <param name="record">The strongly-typed record data containing the fields to update. Must not be <see langword="null"/>.</param>
	/// <param name="query">Optional additional query parameters as a <see cref="ServiceNowParms"/> object.</param>
	/// <param name="apiVersion">The ServiceNow Table API version to use, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="ActivityResponse{T}"/> containing the updated record deserialized as <typeparamref name="TResp"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method supports strongly-typed request and response DTOs. Performs a partial update (PATCH) on a ServiceNow record, modifying only the specified fields.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Activity(Name = "ServiceNow/TableApi/UpdateById", Version = "V2")]
	Task<ActivityResponse<TResp>> UpdateV2Async<TReq, TResp>(
		string tableName,
		string sysId,
		TReq record,
		ServiceNowParms? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default
		)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Replaces an entire record in a ServiceNow table by sys_id using strongly-typed request and response DTOs, overwriting all fields.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the replacement record data. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the replaced record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The unique sys_id of the record to replace.</param>
	/// <param name="record">The strongly-typed replacement record data. Must not be <see langword="null"/>.</param>
	/// <param name="query">Optional additional query parameters as a <see cref="ServiceNowParms"/> object.</param>
	/// <param name="apiVersion">The ServiceNow Table API version to use, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="ActivityResponse{T}"/> containing the replaced record deserialized as <typeparamref name="TResp"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method supports strongly-typed request and response DTOs. Performs a full replacement (PUT) of a ServiceNow record, requiring all fields to be specified.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	[Activity(Name = "ServiceNow/TableApi/ReplaceById", Version = "V2")]
	Task<ActivityResponse<TResp>> ReplaceV2Async<TReq, TResp>(
		string tableName,
		string sysId,
		TReq record,
		ServiceNowParms? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default
		)
		where TReq : class
		where TResp : class;

	/// <summary>
	/// Deletes a record from a ServiceNow table by its unique sys_id.
	/// </summary>
	/// <param name="tableName">The name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The unique sys_id of the record to delete.</param>
	/// <param name="apiVersion">The ServiceNow Table API version to use (default is "v2").</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an <see cref="ActivityResponse{T}"/> with <see langword="true"/> if deleted, <see langword="false"/> if not found.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Deletes a ServiceNow record by sys_id with robust error handling and idempotent deletion support.
	/// </para>
	/// </remarks>
	[Activity(Name = "ServiceNow/TableApi/DeleteById", Version = "V1")]
	Task<ActivityResponse<bool>> DeleteRecordV1Async(
		string tableName,
		string sysId,
		string apiVersion = "v2"
	);
}
