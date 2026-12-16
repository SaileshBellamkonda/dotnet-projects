// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Internal;

internal sealed partial class ServiceNowTableApiSteps
{
	/// <summary>
	/// Queries records from a ServiceNow table using the Table API with a strongly-typed response DTO.
	/// Handles pagination automatically and maps query parameters for the ServiceNow API.
	/// </summary>
	/// <typeparam name="T">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">The name of the ServiceNow table to query.</param>
	/// <param name="query">Extended query parameters for filtering, pagination, and field selection.</param>
	/// <param name="apiVersion">The ServiceNow Table API version to use, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// An <see cref="StepResponse{T}"/> containing the queried records deserialized as <typeparamref name="T"/>, or error details on failure.
	/// </returns>
	/// <exception cref="StepFailureException">Thrown when the ServiceNow API call fails or an unexpected error occurs.</exception>
	/// <remarks>
	/// <para>
	/// This method uses automatic pagination via <see cref="IServiceNowTableApiClient.QueryAsync{TResp}"/> and collects all records.
	/// It maps domain query parameters to the HTTP model and tracks telemetry for executions and failures.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await steps.GetV2Async&lt;IncidentDto&gt;("incident", new ServiceNowParmsExtended("active=true"));
	/// if (response.Code == StepCode.Success) {
	///     foreach (var record in response.Data) { /* process record */ }
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="IServiceNowTableApiSteps.GetV2Async{T}(string, ServiceNowParmsExtended, string, CancellationToken)"/>
	/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API</seealso>
	public async Task<StepResponse<IEnumerable<T>>> GetV2Async<T>(
		string tableName,
		ServiceNowParmsExtended query,
		string? apiVersion = null,
		CancellationToken cancellationToken = default
		) where T : class
	{
		_activeGetRecordsV2.Add(1); // Increment active counter
		_getRecordsV2Count.Add(1); // Increment run counter
		try
		{
			// Map domain query parameters to HTTP model
			ServiceNowParmsExtended queryParams = new()
			{
				Fields = ["sys_id", "number", "short_description", "description", "state"],
			};

			if (query is not null)
			{
				PopulateHttpParams(query, queryParams);
			}

			try
			{
				List<T> response = await _serviceNowHttpClient.QueryAsync<T>(tableName, queryParams, apiVersion, cancellationToken)
										.ToListAsync(cancellationToken).ConfigureAwait(false);

				return new()
				{
					Code = StepCode.Success,
					Data = response
				};
			}
			catch (ApiException apiEx)
			{
				// Handle API exceptions separately if needed
				_logger?.LogException($"API exception occurred: {apiEx.Message}", apiEx);
				_getRecordsV2FailureCount.Add(1);
				return new()
				{
					Code = StepCode.Failure,
					Error = $"ServiceNow API error: Status Code = {apiEx.StatusCode}, Message = {apiEx.Message}"
				};
			}
		}
		catch (Exception ex)
		{
			_getRecordsV2FailureCount.Add(1); // Increment failure counter
			_logger?.LogException(ex.Message, ex); // Log exception for diagnostics
			throw new StepFailureException(ex.Message, ex); // Rethrow so the step dispatcher records the failure
		}
		finally
		{
			_activeGetRecordsV2.Add(-1); // Decrement active counter
		}
	}

	/// <summary>
	/// Retrieves a single record from the specified ServiceNow table by sys_id using a strongly-typed response DTO.
	/// Tracks telemetry for execution and failures, and maps domain query parameters to the HTTP model.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">Name of the ServiceNow table to query.</param>
	/// <param name="sysId">The sys_id of the record to retrieve.</param>
	/// <param name="query">Optional domain query parameters for customizing the API call.</param>
	/// <param name="apiVersion">ServiceNow API version, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// An <see cref="StepResponse{TResp}"/> containing the record deserialized as <typeparamref name="TResp"/>, or a not-found response if the record does not exist.
	/// </returns>
	/// <exception cref="StepFailureException">Thrown when the ServiceNow API call fails or an unexpected error occurs.</exception>
	/// <remarks>
	/// <para>
	/// Increments counters for telemetry, maps domain parameters, and handles error logging and propagation.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var response = await steps.GetV2Async&lt;IncidentResponse&gt;("incident", "sys_id_value");
	/// if (response.Code == StepCode.Success) { /* use response.Data */ }
	/// </code>
	/// </example>
	/// <seealso cref="IServiceNowTableApiSteps.GetV2Async{TResp}(string, string, ServiceNowParms, string, CancellationToken)"/>
	/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API</seealso>
	public async Task<StepResponse<TResp>> GetV2Async<TResp>(
		string tableName,
		string sysId,
		ServiceNowParms? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default)
		where TResp : class
	{
		// Increment active and run counters for telemetry
		_activeGetRecordByIdV2.Add(1);
		_getRecordByIdV2Count.Add(1);
		try
		{
			// Map domain query parameters to HTTP model for ServiceNow API
			ServiceNowParms queryParams = new();
			if (query is not null)
			{
				PopulateHttpParams(query, queryParams);
			}

			try
			{
				// Call ServiceNow API to get the record by sys_id, using versioned or default endpoint
				using ApiResponse<TResp> response = apiVersion is not null
					? await _serviceNowHttpClient.GetAsync<TResp>(tableName, sysId, apiVersion, queryParams, cancellationToken).ConfigureAwait(false)
					: await _serviceNowHttpClient.GetAsync<TResp>(tableName, sysId, queryParams, cancellationToken).ConfigureAwait(false);

				if (response.IsSuccessStatusCode && response.Content is not null)
				{
					// Return success with record data
					return new()
					{
						Code = StepCode.Success,
						Data = response.Content
					};
				}
				else if (response.StatusCode == HttpStatusCode.NotFound)
				{
					// Record not found
					return new() { Code = StepCode.NotFound };
				}
				_getRecordByIdV2FailureCount.Add(1);
				// Return failure with error details
				return new()
				{
					Code = StepCode.Failure,
					Error = $"Failed to get record {sysId} from {tableName}. Status code: {response.StatusCode}"
				};
			}
			catch (ApiException apiEx)
			{
				// Handle API exceptions separately
				_logger?.LogException($"API exception occurred: {apiEx.Message}", apiEx);
				_getRecordByIdV2FailureCount.Add(1);
				return new()
				{
					Code = StepCode.Failure,
					Error = $"ServiceNow API error: Status Code = {apiEx.StatusCode}, Message = {apiEx.Message}"
				};
			}
		}
		catch (Exception ex)
		{
			// Increment failure counter and log exception for diagnostics
			_getRecordByIdV2FailureCount.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new StepFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter for telemetry
			_activeGetRecordByIdV2.Add(-1);
		}
	}
}
