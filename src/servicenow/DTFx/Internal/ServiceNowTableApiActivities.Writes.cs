// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Internal;

internal sealed partial class ServiceNowTableApiActivities
{
	/// <summary>
	/// Creates a new record in the specified ServiceNow table using strongly-typed request and response DTOs.
	/// Tracks telemetry for execution and failures, and copies the caller's query parameters onto the request parameters.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the record to create. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the created record. Must be a reference type.</typeparam>
	/// <param name="tableName">Name of the ServiceNow table to create the record in.</param>
	/// <param name="record">The strongly-typed record data to create.</param>
	/// <param name="query">Optional query parameters for customizing the API call.</param>
	/// <param name="apiVersion">ServiceNow API version, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// An <see cref="ActivityResponse{TResp}"/> containing the created record deserialized as <typeparamref name="TResp"/>, or error details on failure.
	/// </returns>
	/// <exception cref="DurableTaskFailureException">Thrown when the ServiceNow API call fails or an unexpected error occurs.</exception>
	/// <remarks>
	/// <para>
	/// Increments counters for telemetry, copies the query parameters, and handles error logging and propagation.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// ActivityResponse&lt;IncidentResponse&gt; response = await activities.CreateV2Async&lt;IncidentRequest, IncidentResponse&gt;("incident", new IncidentRequest { ShortDescription = "Test" });
	/// if (response.Code == ActivityCode.Success) { /* use response.Data */ }
	/// </code>
	/// </example>
	/// <seealso cref="IServiceNowTableApiActivities.CreateV2Async{TReq, TResp}"/>
	/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API</seealso>
	public async Task<ActivityResponse<TResp>> CreateV2Async<TReq, TResp>(
		string tableName,
		TReq record,
		ServiceNowParms? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class
	{
		// The instruments carry no tags: a per-call identifier would mint a new series for every measurement
		// Increment active and run counters for telemetry
		_activeCreateRecordV2.Add(1);
		_createRecordV2Count.Add(1);
		try
		{
			// Copy the caller's query parameters onto the outgoing request parameters
			ServiceNowParms queryParams = new();
			if (query is not null)
			{
				PopulateHttpParams(query, queryParams);
			}

			try
			{
				// Call ServiceNow API to create the record, using versioned or default endpoint
				using ApiResponse<TResp> response = apiVersion is not null
					? await _serviceNowHttpClient.CreateAsync<TReq, TResp>(tableName, apiVersion, record, queryParams, cancellationToken).ConfigureAwait(false)
					: await _serviceNowHttpClient.CreateAsync<TReq, TResp>(tableName, record, queryParams, cancellationToken).ConfigureAwait(false);

				if (response.IsSuccessStatusCode && response.Content is not null)
				{
					// Return success with created record data
					return new()
					{
						Code = ActivityCode.Success,
						Data = response.Content
					};
				}
				else if (response.StatusCode == HttpStatusCode.NotFound)
				{
					// Table not found
					return new() { Code = ActivityCode.NotFound };
				}
				_createRecordV2FailureCount.Add(1);
				// Return failure with error details
				return new()
				{
					Code = ActivityCode.Failure,
					Error = $"Failed to create record in {tableName}. Status code: {response.StatusCode}"
				};
			}
			catch (ApiException apiEx)
			{
				// Handle API exceptions separately
				_logger?.LogException($"API exception occurred: {apiEx.Message}", apiEx);
				_createRecordV2FailureCount.Add(1);
				return new()
				{
					Code = ActivityCode.Failure,
					Error = $"ServiceNow API error: Status Code = {apiEx.StatusCode}, Message = {apiEx.Message}"
				};
			}
		}
		catch (Exception ex)
		{
			// Increment failure counter and log exception for diagnostics
			_createRecordV2FailureCount.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter for telemetry
			_activeCreateRecordV2.Add(-1);
		}
	}

	/// <summary>
	/// Updates fields of an existing record in the specified ServiceNow table by sys_id using strongly-typed request and response DTOs.
	/// Tracks telemetry for execution and failures, and copies the caller's query parameters onto the request parameters.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the record fields to update. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the updated record. Must be a reference type.</typeparam>
	/// <param name="tableName">Name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The sys_id of the record to update.</param>
	/// <param name="record">The strongly-typed record data containing the fields to update.</param>
	/// <param name="query">Optional query parameters for customizing the API call.</param>
	/// <param name="apiVersion">ServiceNow API version, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// An <see cref="ActivityResponse{TResp}"/> containing the updated record deserialized as <typeparamref name="TResp"/>, or error details on failure.
	/// </returns>
	/// <exception cref="DurableTaskFailureException">Thrown when the ServiceNow API call fails or an unexpected error occurs.</exception>
	/// <remarks>
	/// <para>
	/// Performs a partial update (PATCH) on a ServiceNow record, modifying only the specified fields.
	/// Increments counters for telemetry, copies the query parameters, and handles error logging and propagation.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// ActivityResponse&lt;IncidentResponse&gt; response = await activities.UpdateV2Async&lt;IncidentRequest, IncidentResponse&gt;("incident", "sys_id_value", new IncidentRequest { State = "2" });
	/// if (response.Code == ActivityCode.Success) { /* use response.Data */ }
	/// </code>
	/// </example>
	/// <seealso cref="IServiceNowTableApiActivities.UpdateV2Async{TReq, TResp}"/>
	/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API</seealso>
	public async Task<ActivityResponse<TResp>> UpdateV2Async<TReq, TResp>(
		string tableName,
		string sysId,
		TReq record,
		ServiceNowParms? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class
	{
		// The instruments carry no tags: a per-call identifier would mint a new series for every measurement
		// Increment active and run counters for telemetry
		_activeUpdateRecordV2.Add(1);
		_updateRecordV2Count.Add(1);
		try
		{
			// Copy the caller's query parameters onto the outgoing request parameters
			ServiceNowParms queryParams = new();
			if (query is not null)
			{
				PopulateHttpParams(query, queryParams);
			}

			try
			{
				// Call ServiceNow API to update the record by sys_id, using versioned or default endpoint
				using ApiResponse<TResp> response = apiVersion is not null
					? await _serviceNowHttpClient.UpdateAsync<TReq, TResp>(tableName, sysId, apiVersion, record, queryParams, cancellationToken).ConfigureAwait(false)
					: await _serviceNowHttpClient.UpdateAsync<TReq, TResp>(tableName, sysId, record, queryParams, cancellationToken).ConfigureAwait(false);

				if (response.IsSuccessStatusCode && response.Content is not null)
				{
					// Return success with updated record data
					return new()
					{
						Code = ActivityCode.Success,
						Data = response.Content
					};
				}
				else if (response.StatusCode == HttpStatusCode.NotFound)
				{
					// Record not found
					return new() { Code = ActivityCode.NotFound };
				}
				_updateRecordV2FailureCount.Add(1);
				// Return failure with error details
				return new()
				{
					Code = ActivityCode.Failure,
					Error = $"Failed to update record {sysId} in {tableName}. Status code: {response.StatusCode}"
				};
			}
			catch (ApiException apiEx)
			{
				// Handle API exceptions separately
				_logger?.LogException($"API exception occurred: {apiEx.Message}", apiEx);
				_updateRecordV2FailureCount.Add(1);
				return new()
				{
					Code = ActivityCode.Failure,
					Error = $"ServiceNow API error: Status Code = {apiEx.StatusCode}, Message = {apiEx.Message}"
				};
			}
		}
		catch (Exception ex)
		{
			// Increment failure counter and log exception for diagnostics
			_updateRecordV2FailureCount.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter for telemetry
			_activeUpdateRecordV2.Add(-1);
		}
	}

	/// <summary>
	/// Replaces an existing record in the specified ServiceNow table by sys_id using strongly-typed request and response DTOs.
	/// Tracks telemetry for execution and failures, and copies the caller's query parameters onto the request parameters.
	/// </summary>
	/// <typeparam name="TReq">The type of the request DTO representing the replacement record data. Must be a reference type.</typeparam>
	/// <typeparam name="TResp">The type of the response DTO representing the replaced record. Must be a reference type.</typeparam>
	/// <param name="tableName">Name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The sys_id of the record to replace.</param>
	/// <param name="record">The strongly-typed replacement record data.</param>
	/// <param name="query">Optional query parameters for customizing the API call.</param>
	/// <param name="apiVersion">ServiceNow API version, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// An <see cref="ActivityResponse{TResp}"/> containing the replaced record deserialized as <typeparamref name="TResp"/>, or error details on failure.
	/// </returns>
	/// <exception cref="DurableTaskFailureException">Thrown when the ServiceNow API call fails or an unexpected error occurs.</exception>
	/// <remarks>
	/// <para>
	/// Performs a full replacement (PUT) of a ServiceNow record, requiring all fields to be specified.
	/// Increments counters for telemetry, copies the query parameters, and handles error logging and propagation.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// ActivityResponse&lt;IncidentResponse&gt; response = await activities.ReplaceV2Async&lt;IncidentRequest, IncidentResponse&gt;("incident", "sys_id_value", new IncidentRequest { ShortDescription = "Updated" });
	/// if (response.Code == ActivityCode.Success) { /* use response.Data */ }
	/// </code>
	/// </example>
	/// <seealso cref="IServiceNowTableApiActivities.ReplaceV2Async{TReq, TResp}"/>
	/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API</seealso>
	public async Task<ActivityResponse<TResp>> ReplaceV2Async<TReq, TResp>(
		string tableName,
		string sysId,
		TReq record,
		ServiceNowParms? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class
	{
		// The instruments carry no tags: a per-call identifier would mint a new series for every measurement
		// Increment active and run counters for telemetry
		_activeReplaceRecordV2.Add(1);
		_replaceRecordV2Count.Add(1);
		try
		{
			// Copy the caller's query parameters onto the outgoing request parameters
			ServiceNowParms queryParams = new();
			if (query is not null)
			{
				PopulateHttpParams(query, queryParams);
			}

			try
			{
				// Call ServiceNow API to replace the record by sys_id, using versioned or default endpoint
				using ApiResponse<TResp> response = apiVersion is not null
					? await _serviceNowHttpClient.ReplaceAsync<TReq, TResp>(tableName, sysId, apiVersion, record, queryParams, cancellationToken).ConfigureAwait(false)
					: await _serviceNowHttpClient.ReplaceAsync<TReq, TResp>(tableName, sysId, record, queryParams, cancellationToken).ConfigureAwait(false);

				if (response.IsSuccessStatusCode && response.Content is not null)
				{
					// Return success with replaced record data
					return new()
					{
						Code = ActivityCode.Success,
						Data = response.Content
					};
				}
				else if (response.StatusCode == HttpStatusCode.NotFound)
				{
					// Record not found
					return new() { Code = ActivityCode.NotFound };
				}
				_replaceRecordV2FailureCount.Add(1);
				// Return failure with error details
				return new()
				{
					Code = ActivityCode.Failure,
					Error = $"Failed to replace record {sysId} in {tableName}. Status code: {response.StatusCode}"
				};
			}
			catch (ApiException apiEx)
			{
				// Handle API exceptions separately
				_logger?.LogException($"API exception occurred: {apiEx.Message}", apiEx);
				_replaceRecordV2FailureCount.Add(1);
				return new()
				{
					Code = ActivityCode.Failure,
					Error = $"ServiceNow API error: Status Code = {apiEx.StatusCode}, Message = {apiEx.Message}"
				};
			}
		}
		catch (Exception ex)
		{
			// Increment failure counter and log exception for diagnostics
			_replaceRecordV2FailureCount.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter for telemetry
			_activeReplaceRecordV2.Add(-1);
		}
	}
}
