// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Defines HTTP client interface for ServiceNow Import Set API operations.
/// </summary>
/// <remarks>
/// Supports importing and retrieving records from ServiceNow staging tables using Refit. All methods return <see cref="ApiResponse{T}"/> with <see cref="CancellationToken"/> support.
/// </remarks>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_ImportSetAPI">ServiceNow Import Set API Documentation</seealso>
/// <seealso cref="ServiceNowImportSetResponse"/>
/// <seealso cref="ApiResponse{T}"/>
/// <seealso href="https://docs.servicenow.com/bundle/tokyo-application-development/page/integrate/inbound-rest/concept/c_ImportSetAPI.html">ServiceNow Import Set API Documentation</seealso>
[Headers("Accept: application/json", "Content-Type: application/json")]
public interface IServiceNowImportApiClient
{
	/// <summary>
	/// Imports data into a ServiceNow import set table.
	/// </summary>
	/// <param name="stagingTableName">The name of the ServiceNow import set staging table to which the record will be imported. Must match the target table in ServiceNow.</param>
	/// <param name="record">A dictionary representing the record to import, with field names as keys and their corresponding values. All required fields for the staging table must be provided.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Allows the operation to be cancelled.</param>
	/// <returns>A <c>Task&lt;ApiResponse&lt;ServiceNowImportSetResponse&gt;&gt;</c> representing the asynchronous operation, containing the import set result from ServiceNow.</returns>
	/// <remarks>
	/// This method sends a POST request to the ServiceNow Import Set API to import a record into the specified staging table. The operation is asynchronous and supports cancellation.
	/// Ensure that authentication is configured on the HTTP client. The response includes the import set result, which can be used to track the import status.
	/// </remarks>
	/// <example>
	/// <code>
	/// var record = new Dictionary&lt;string, object&gt; { [&quot;short_description&quot;] = &quot;Example&quot;, [&quot;priority&quot;] = &quot;2&quot; };
	/// var response = await client.PostAsync(&quot;u_incident_staging&quot;, record, &quot;v2&quot;);
	/// if (response.IsSuccessStatusCode) { Console.WriteLine(response.Content.Result.ImportSet); }
	/// </code>
	/// </example>
	[Post("/api/now/import/{staging_table_name}")]
	Task<ApiResponse<ServiceNowImportSetResponse>> PostAsync(
		[AliasAs("staging_table_name")] string stagingTableName,
		[Body] IDictionary<string, object> record,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Imports data into a ServiceNow import set table.
	/// </summary>
	/// <param name="stagingTableName">The name of the ServiceNow import set staging table to which the record will be imported. Must match the target table in ServiceNow.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="record">A dictionary representing the record to import, with field names as keys and their corresponding values. All required fields for the staging table must be provided.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Allows the operation to be cancelled.</param>
	/// <returns>A <c>Task&lt;ApiResponse&lt;ServiceNowImportSetResponse&gt;&gt;</c> representing the asynchronous operation, containing the import set result from ServiceNow.</returns>
	/// <remarks>
	/// This method sends a POST request to the ServiceNow Import Set API to import a record into the specified staging table. The operation is asynchronous and supports cancellation.
	/// Ensure that authentication is configured on the HTTP client. The response includes the import set result, which can be used to track the import status.
	/// </remarks>
	/// <example>
	/// <code>
	/// var record = new Dictionary&lt;string, object&gt; { [&quot;short_description&quot;] = &quot;Example&quot;, [&quot;priority&quot;] = &quot;2&quot; };
	/// var response = await client.PostAsync(&quot;u_incident_staging&quot;, record, &quot;v2&quot;);
	/// if (response.IsSuccessStatusCode) { Console.WriteLine(response.Content.Result.ImportSet); }
	/// </code>
	/// </example>
	[Post("/api/now/{api_version}/import/{staging_table_name}")]
	Task<ApiResponse<ServiceNowImportSetResponse>> PostAsync(
		[AliasAs("staging_table_name")] string stagingTableName,
		[AliasAs("api_version")] string apiVersion,
		[Body] IDictionary<string, object> record,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves the result of an import set by sys_id.
	/// </summary>
	/// <param name="stagingTableName">The name of the ServiceNow import set staging table from which to retrieve the result.</param>
	/// <param name="sysId">The <c>sys_id</c> of the import set result to retrieve. This is typically obtained from a previous import operation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Allows the operation to be cancelled.</param>
	/// <returns>A <c>Task&lt;ApiResponse&lt;ServiceNowImportSetResponse&gt;&gt;</c> representing the asynchronous operation, containing the import set result from ServiceNow.</returns>
	/// <remarks>
	/// This method sends a GET request to the ServiceNow Import Set API to retrieve the result of a previously imported record by its <c>sys_id</c>.
	/// Ensure that authentication is configured on the HTTP client. The response includes the import set result details.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.GetAsync(&quot;u_incident_staging&quot;, &quot;1234567890abcdef&quot;);
	/// if (response.IsSuccessStatusCode) { Console.WriteLine(response.Content.Result.ImportSet); }
	/// </code>
	/// </example>
	[Get("/api/now/import/{staging_table_name}/{sys_id}")]
	Task<ApiResponse<ServiceNowImportSetResponse>> GetAsync(
		[AliasAs("staging_table_name")] string stagingTableName,
		[AliasAs("sys_id")] string sysId,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves the result of an import set by sys_id.
	/// </summary>
	/// <param name="stagingTableName">The name of the ServiceNow import set staging table from which to retrieve the result.</param>
	/// <param name="sysId">The <c>sys_id</c> of the import set result to retrieve. This is typically obtained from a previous import operation.</param>
	/// <param name="apiVersion">The ServiceNow API version to use.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Allows the operation to be cancelled.</param>
	/// <returns>A <c>Task&lt;ApiResponse&lt;ServiceNowImportSetResponse&gt;&gt;</c> representing the asynchronous operation, containing the import set result from ServiceNow.</returns>
	/// <remarks>
	/// This method sends a GET request to the ServiceNow Import Set API to retrieve the result of a previously imported record by its <c>sys_id</c>.
	/// Ensure that authentication is configured on the HTTP client. The response includes the import set result details.
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await client.GetAsync(&quot;u_incident_staging&quot;, &quot;1234567890abcdef&quot;);
	/// if (response.IsSuccessStatusCode) { Console.WriteLine(response.Content.Result.ImportSet); }
	/// </code>
	/// </example>
	[Get("/api/now/{api_version}/import/{staging_table_name}/{sys_id}")]
	Task<ApiResponse<ServiceNowImportSetResponse>> GetAsync(
		[AliasAs("staging_table_name")] string stagingTableName,
		[AliasAs("sys_id")] string sysId,
		[AliasAs("api_version")] string apiVersion,
		CancellationToken cancellationToken = default);
}
