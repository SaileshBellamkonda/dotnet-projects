// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Defines a comprehensive contract for ServiceNow Import Set API activities, enabling robust integration with ServiceNow import set staging tables within Durable Task Framework (DTFx) orchestrations.
/// </summary>
/// <remarks>
/// <para>
/// This interface exposes asynchronous methods for posting and retrieving records to and from ServiceNow import set tables. It is designed for ITSM automation scenarios where reliable, versioned, and strongly-typed ServiceNow import operations are required in orchestrated workflows.
/// </para>
/// <para>
/// Key responsibilities and capabilities:
/// <list type="bullet">
///   <item>Abstracts ServiceNow import set API operations for use in DTFx orchestrations and activities, decoupling orchestration logic from ServiceNow API details.</item>
///   <item>Supports both posting new records and retrieving existing records by <see langword="sys_id"/>.</item>
///   <item>Enforces strong typing and consistent response handling via <see cref="ActivityResponse{T}"/> and <see cref="ServiceNowImportSetResponse"/>, simplifying error handling and result processing.</item>
///   <item>Provides logical activity names and versioning through <see cref="ActivityAttribute"/> for seamless DTFx orchestration binding and upgrade management.</item>
///   <item>Enables integration with ServiceNow authentication, error handling, and response mapping best practices.</item>
/// </list>
/// </para>
/// <para>
/// Integration notes and usage guidelines:
/// <list type="bullet">
///   <item>Each method is decorated with an <see cref="ActivityAttribute"/> specifying the logical activity name and version, which is critical for DTFx orchestration versioning and binding.</item>
///   <item>Implementations must handle ServiceNow authentication (OAuth2, Basic Auth, etc.), error handling (HTTP errors, ServiceNow error payloads), and response mapping to domain models.</item>
///   <item>API versioning allows for seamless upgrades and compatibility with ServiceNow platform changes.</item>
///   <item>All methods are asynchronous and support cancellation via <see cref="CancellationToken"/> in implementation, enabling scalable and responsive orchestrations.</item>
///   <item>DTOs and responses are validated and versioned to ensure contract stability across orchestrations and activity implementations.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Example usage in a DTFx orchestration, through the activity client:
/// IServiceNowImportApiActivities importApi = context.CreateClient&lt;IServiceNowImportApiActivities&gt;();
/// ActivityResponse&lt;ServiceNowImportSetResponse&gt; response = await importApi.PostV2Async(
///     "u_custom_import_table",
///     new Dictionary&lt;string, object&gt; { ["short_description"] = "Test import" },
///     apiVersion: "v2"
/// ).ConfigureAwait(true);
/// if (response.Code == ActivityCode.Success)
/// {
///     foreach (ServiceNowImportSetResultItem item in response.Data!.Result)
///     {
///         // Process item.SysId, item.Status, etc.
///     }
/// }
/// </code>
/// </example>
/// <seealso cref="ServiceNowImportSetResponse"/>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_ImportSetAPI">ServiceNow Import Set API Documentation</seealso>
public interface IServiceNowImportApiActivities
{
	/// <summary>
	/// Asynchronously posts a record to a ServiceNow import set staging table using the V2 Import Set API.
	/// </summary>
	/// <param name="stagingTableName">The name of the ServiceNow import set staging table (e.g., "u_custom_import_table").</param>
	/// <param name="record">A dictionary representing the record to post, where each key is a field name and each value is the corresponding field value.</param>
	/// <param name="apiVersion">The ServiceNow API version to use (e.g., "v2"). If <see langword="null"/>, the default version is used.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an <see cref="ActivityResponse{T}"/> containing the import set response.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Posts a new record to the specified ServiceNow import set staging table using the V2 API.
	/// </para>
	/// </remarks>
	[Activity(Name = "ServiceNow/ImportApi/Post", Version = "V2")]
	Task<ActivityResponse<ServiceNowImportSetResponse>> PostV2Async(
		string stagingTableName,
		IDictionary<string, object> record,
		string? apiVersion = null
	);

	/// <summary>
	/// Asynchronously retrieves a record from a ServiceNow import set staging table by sys_id using the V2 Import Set API.
	/// </summary>
	/// <param name="stagingTableName">The name of the ServiceNow import set staging table (e.g., "u_custom_import_table").</param>
	/// <param name="sysId">The sys_id of the record to retrieve. This must be a valid ServiceNow sys_id value.</param>
	/// <param name="apiVersion">The ServiceNow API version to use (e.g., "v2"). If <see langword="null"/>, the default version is used.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an <see cref="ActivityResponse{T}"/> containing the import set response.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Retrieves a specific record from the specified ServiceNow import set staging table by its sys_id using the V2 API.
	/// </para>
	/// </remarks>
	[Activity(Name = "ServiceNow/ImportApi/GetById", Version = "V2")]
	Task<ActivityResponse<ServiceNowImportSetResponse>> GetV2Async(
		string stagingTableName,
		string sysId,
		string? apiVersion = null
	);

}
