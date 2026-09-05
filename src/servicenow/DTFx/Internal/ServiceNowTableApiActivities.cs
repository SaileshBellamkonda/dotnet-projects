// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Internal;

/// <summary>
/// Implements ServiceNow Table API activities for DTFx orchestrations with telemetry-enabled CRUD operations.
/// </summary>
/// <remarks>
/// <para>
/// Provides query, create, update, replace, and delete operations for ServiceNow tables. Integrates OpenTelemetry for metrics and error tracking.
/// </para>
/// </remarks>
/// <seealso cref="IServiceNowTableApiActivities"/>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API Documentation</seealso>
[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Catching general exceptions is required to ensure all ServiceNow API failures are logged and surfaced as DurableTaskFailureException for reliable orchestration error propagation. This is a deliberate design choice for orchestrator safety and observability.")]
internal sealed class ServiceNowTableApiActivities : IServiceNowTableApiActivities
{
	#region Meters
	/// <summary>
	/// Meter instance for telemetry (metrics collection).
	/// Used to create counters and up/down counters for activity monitoring.
	/// </summary>
	private readonly Meter _meterV1;
	#endregion

	#region Meter V1 Counters
	/// <summary>
	/// Tracks the total number of times <see cref="DeleteRecordV1Async"/> is executed.
	/// Used for monitoring API usage and throughput.
	/// </summary>
	private readonly Counter<long> _deleteRecordV1Count;

	/// <summary>
	/// Tracks the number of failures encountered by <see cref="DeleteRecordV1Async"/>.
	/// Used for error rate monitoring and alerting.
	/// </summary>
	private readonly Counter<long> _deleteRecordV1FailureCount;

	/// <summary>
	/// Tracks the number of active <see cref="DeleteRecordV1Async"/> operations at any given time.
	/// Useful for concurrency and load analysis.
	/// </summary>
	private readonly UpDownCounter<long> _activeDeleteRecordV1;
	#endregion

	#region Meter V2 Counters
	/// <summary>
	/// Tracks the total number of times <see cref="GetV2Async{T}(string, ServiceNowParmsExtended, string, CancellationToken)"/> is executed.
	/// Used for monitoring API usage and throughput.
	/// </summary>
	private readonly Counter<long> _getRecordsV2Count;

	/// <summary>
	/// Tracks the number of failures encountered by <see cref="GetV2Async{T}(string, ServiceNowParmsExtended, string, CancellationToken)"/>.
	/// Used for error rate monitoring and alerting.
	/// </summary>
	private readonly Counter<long> _getRecordsV2FailureCount;

	/// <summary>
	/// Tracks the number of active <see cref="GetV2Async{T}(string, ServiceNowParmsExtended, string, CancellationToken)"/> operations at any given time.
	/// Useful for concurrency and load analysis.
	/// </summary>
	private readonly UpDownCounter<long> _activeGetRecordsV2;

	/// <summary>
	/// Tracks the total number of times <see cref="CreateV2Async{TReq, TResp}"/> is executed.
	/// Used for monitoring API usage and throughput.
	/// </summary>
	private readonly Counter<long> _createRecordV2Count;

	/// <summary>
	/// Tracks the number of failures encountered by <see cref="CreateV2Async{TReq, TResp}"/>.
	/// Used for error rate monitoring and alerting.
	/// </summary>
	private readonly Counter<long> _createRecordV2FailureCount;

	/// <summary>
	/// Tracks the number of active <see cref="CreateV2Async{TReq, TResp}"/> operations at any given time.
	/// Useful for concurrency and load analysis.
	/// </summary>
	private readonly UpDownCounter<long> _activeCreateRecordV2;

	/// <summary>
	/// Tracks the total number of times <see cref="GetV2Async{TResp}(string, string, ServiceNowParms, string, CancellationToken)"/> is executed.
	/// Used for monitoring API usage and throughput.
	/// </summary>
	private readonly Counter<long> _getRecordByIdV2Count;

	/// <summary>
	/// Tracks the number of failures encountered by <see cref="GetV2Async{TResp}(string, string, ServiceNowParms, string, CancellationToken)"/>.
	/// Used for error rate monitoring and alerting.
	/// </summary>
	private readonly Counter<long> _getRecordByIdV2FailureCount;

	/// <summary>
	/// Tracks the number of active <see cref="GetV2Async{TResp}(string, string, ServiceNowParms, string, CancellationToken)"/> operations at any given time.
	/// Useful for concurrency and load analysis.
	/// </summary>
	private readonly UpDownCounter<long> _activeGetRecordByIdV2;

	/// <summary>
	/// Tracks the total number of times <see cref="UpdateV2Async{TReq, TResp}"/> is executed.
	/// Used for monitoring API usage and throughput.
	/// </summary>
	private readonly Counter<long> _updateRecordV2Count;

	/// <summary>
	/// Tracks the number of failures encountered by <see cref="UpdateV2Async{TReq, TResp}"/>.
	/// Used for error rate monitoring and alerting.
	/// </summary>
	private readonly Counter<long> _updateRecordV2FailureCount;

	/// <summary>
	/// Tracks the number of active <see cref="UpdateV2Async{TReq, TResp}"/> operations at any given time.
	/// Useful for concurrency and load analysis.
	/// </summary>
	private readonly UpDownCounter<long> _activeUpdateRecordV2;

	/// <summary>
	/// Tracks the total number of times <see cref="ReplaceV2Async{TReq, TResp}"/> is executed.
	/// Used for monitoring API usage and throughput.
	/// </summary>
	private readonly Counter<long> _replaceRecordV2Count;

	/// <summary>
	/// Tracks the number of failures encountered by <see cref="ReplaceV2Async{TReq, TResp}"/>.
	/// Used for error rate monitoring and alerting.
	/// </summary>
	private readonly Counter<long> _replaceRecordV2FailureCount;

	/// <summary>
	/// Tracks the number of active <see cref="ReplaceV2Async{TReq, TResp}"/> operations at any given time.
	/// Useful for concurrency and load analysis.
	/// </summary>
	private readonly UpDownCounter<long> _activeReplaceRecordV2;
	#endregion

	/// <summary>
	/// Logger for activity execution details. Used for diagnostics and error reporting.
	/// </summary>
	private readonly ILogger<ServiceNowTableApiActivities>? _logger;

	/// <summary>
	/// ServiceNow HTTP client for API communication. All ServiceNow API calls are routed through this client.
	/// </summary>
	private readonly IServiceNowTableApiClient _serviceNowHttpClient;

	/// <summary>
	/// Default query parameters for ServiceNow API calls. Used when no custom query is provided.
	/// </summary>
	private static readonly ServiceNowParms _defaultServiceNowParms = new()
	{
		Fields = ["sys_id", "number"],
	};

	/// <summary>
	/// Copies the caller's query parameters onto the parameters sent to ServiceNow, filling in the defaults the activity applies for members the caller left unset.
	/// </summary>
	/// <remarks>
	/// The caller's object is only read, so a parameter set that arrives as an activity argument is never changed. The display value preference defaults to <see cref="ServiceNowEnums.DisplayValuePreference.True"/>.
	/// </remarks>
	/// <param name="query">The query parameters the caller supplied.</param>
	/// <param name="queryParams">The parameters to send to ServiceNow, pre-filled with the activity's default field list.</param>
	private static void PopulateHttpParams(ServiceNowParms query, ServiceNowParms queryParams)
	{
		queryParams.ExcludeReferenceLink = query.ExcludeReferenceLink;
		queryParams.InputUsesDisplayValue = query.InputUsesDisplayValue;

		queryParams.QueryNoDomain = query.QueryNoDomain ?? queryParams.QueryNoDomain ?? _defaultServiceNowParms.QueryNoDomain;
		queryParams.View = query.View ?? queryParams.View ?? _defaultServiceNowParms.View;
		queryParams.Fields = query.Fields ?? queryParams.Fields ?? _defaultServiceNowParms.Fields;
		queryParams.DisplayValuePreference = query.DisplayValuePreference ?? ServiceNowEnums.DisplayValuePreference.True;

		if (query is ServiceNowParmsExtended parmsExtended
			&& queryParams is ServiceNowParmsExtended httpParamsExtended)
		{
			httpParamsExtended.Limit = parmsExtended.Limit;
			httpParamsExtended.Offset = parmsExtended.Offset;
			httpParamsExtended.NoCount = parmsExtended.NoCount;
			httpParamsExtended.QueryCategory = parmsExtended.QueryCategory;
			httpParamsExtended.SuppressPaginationHeader = parmsExtended.SuppressPaginationHeader;
			httpParamsExtended.QueryString = parmsExtended.QueryString;
		}
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowTableApiActivities"/> class with required dependencies.
	/// Sets up telemetry metrics for monitoring all ITSM operations.
	/// </summary>
	/// <param name="serviceNowHttpClient">The HTTP client for ServiceNow API communication.</param>
	/// <param name="logger">Optional logger for recording activity execution details.</param>
	/// <param name="meterFactory">Optional meter factory for creating telemetry metrics.</param>
	public ServiceNowTableApiActivities(
		IServiceNowTableApiClient serviceNowHttpClient,
		ILogger<ServiceNowTableApiActivities>? logger,
		IMeterFactory? meterFactory
		)
	{
		_logger = logger;
		_serviceNowHttpClient = serviceNowHttpClient;
		// Use provided meter factory or fallback to shared instance
		_meterV1 = meterFactory?.Create(DTFxMeter.Instance.Name, "V1") ?? DTFxMeter.Instance;

		// Initialize V1 Table API counters and meters for telemetry
		_deleteRecordV1Count = _meterV1.CreateCounter<long>("activity.servicenow_table_api.delete_record_v1.runs");
		_deleteRecordV1FailureCount = _meterV1.CreateCounter<long>("activity.servicenow_table_api.delete_record_v1.failures");
		_activeDeleteRecordV1 = _meterV1.CreateUpDownCounter<long>("activity.servicenow_table_api.delete_record_v1.active");

		// Initialize V2 Table API counters and meters for telemetry
		_getRecordsV2Count = _meterV1.CreateCounter<long>("activity.servicenow_table_api.get_records_v2.runs");
		_getRecordsV2FailureCount = _meterV1.CreateCounter<long>("activity.servicenow_table_api.get_records_v2.failures");
		_activeGetRecordsV2 = _meterV1.CreateUpDownCounter<long>("activity.servicenow_table_api.get_records_v2.active");

		_createRecordV2Count = _meterV1.CreateCounter<long>("activity.servicenow_table_api.create_record_v2.runs");
		_createRecordV2FailureCount = _meterV1.CreateCounter<long>("activity.servicenow_table_api.create_record_v2.failures");
		_activeCreateRecordV2 = _meterV1.CreateUpDownCounter<long>("activity.servicenow_table_api.create_record_v2.active");

		_getRecordByIdV2Count = _meterV1.CreateCounter<long>("activity.servicenow_table_api.get_record_by_id_v2.runs");
		_getRecordByIdV2FailureCount = _meterV1.CreateCounter<long>("activity.servicenow_table_api.get_record_by_id_v2.failures");
		_activeGetRecordByIdV2 = _meterV1.CreateUpDownCounter<long>("activity.servicenow_table_api.get_record_by_id_v2.active");

		_updateRecordV2Count = _meterV1.CreateCounter<long>("activity.servicenow_table_api.update_record_v2.runs");
		_updateRecordV2FailureCount = _meterV1.CreateCounter<long>("activity.servicenow_table_api.update_record_v2.failures");
		_activeUpdateRecordV2 = _meterV1.CreateUpDownCounter<long>("activity.servicenow_table_api.update_record_v2.active");

		_replaceRecordV2Count = _meterV1.CreateCounter<long>("activity.servicenow_table_api.replace_record_v2.runs");
		_replaceRecordV2FailureCount = _meterV1.CreateCounter<long>("activity.servicenow_table_api.replace_record_v2.failures");
		_activeReplaceRecordV2 = _meterV1.CreateUpDownCounter<long>("activity.servicenow_table_api.replace_record_v2.active");
	}

	/// <summary>
	/// Deletes a record from the specified ServiceNow table by sys_id using the Table API.
	/// Tracks telemetry for execution and failures.
	/// </summary>
	/// <param name="tableName">Name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The sys_id of the record to delete.</param>
	/// <param name="apiVersion">ServiceNow API version (default: "v2").</param>
	/// <returns>An <see cref="ActivityResponse{T}"/> indicating success, not found, or failure.</returns>
	/// <exception cref="DurableTaskFailureException">Thrown when the ServiceNow API call fails or an unexpected error occurs.</exception>
	/// <example>
	/// <code>
	/// ActivityResponse&lt;bool&gt; response = await activities.DeleteRecordV1Async("incident", "sys_id_value");
	/// if (response.Code == ActivityCode.Success &amp;&amp; response.Data) { /* record deleted */ }
	/// </code>
	/// </example>
	/// <remarks>
	/// <para>
	/// Increments counters for telemetry and handles error logging and propagation.
	/// </para>
	/// </remarks>
	/// <seealso cref="IServiceNowTableApiActivities.DeleteRecordV1Async"/>
	/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API</seealso>
	public async Task<ActivityResponse<bool>> DeleteRecordV1Async(
		string tableName,
		string sysId,
		string apiVersion = "v2"
	)
	{
		// The instruments carry no tags: a per-call identifier would mint a new series for every measurement
		// Increment active and run counters for telemetry
		_activeDeleteRecordV1.Add(1);
		_deleteRecordV1Count.Add(1);
		try
		{
			// Call ServiceNow API to delete the record by sys_id
			using ApiResponse<ServiceNowTableRecordResult> response = await _serviceNowHttpClient.DeleteRecordAsync(tableName, sysId, apiVersion: apiVersion).ConfigureAwait(false);
			if (response.IsSuccessStatusCode)
			{
				// Return success if record was deleted
				return new()
				{
					Code = ActivityCode.Success,
					Data = true
				};
			}
			else if (response.StatusCode == HttpStatusCode.NotFound)
			{
				// Record not found
				return new() { Code = ActivityCode.NotFound, Data = false };
			}
			_deleteRecordV1FailureCount.Add(1);
			// Return failure with error details
			return new()
			{
				Code = ActivityCode.Failure,
				Data = false,
				Error = $"Failed to delete record {sysId} from {tableName}. Status code: {response.StatusCode}"
			};
		}
		catch (Exception ex)
		{
			// Increment failure counter and log exception for diagnostics
			_deleteRecordV1FailureCount.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter for telemetry
			_activeDeleteRecordV1.Add(-1);
		}
	}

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
	/// An <see cref="ActivityResponse{T}"/> containing the queried records deserialized as <typeparamref name="T"/>, or error details on failure.
	/// </returns>
	/// <exception cref="DurableTaskFailureException">Thrown when the ServiceNow API call fails or an unexpected error occurs.</exception>
	/// <remarks>
	/// <para>
	/// This method uses automatic pagination via <see cref="IServiceNowTableApiClient.QueryAsync{TResp}(string, ServiceNowParmsExtended, string, CancellationToken)"/> and collects all records.
	/// It copies the caller's query parameters onto the request parameters and tracks telemetry for executions and failures.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// ActivityResponse&lt;IEnumerable&lt;IncidentDto&gt;&gt; response = await activities.GetV2Async&lt;IncidentDto&gt;("incident", new ServiceNowParmsExtended { QueryString = "active=true" });
	/// if (response.Code == ActivityCode.Success) {
	///     foreach (IncidentDto record in response.Data!) { /* process record */ }
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="IServiceNowTableApiActivities.GetV2Async{T}(string, ServiceNowParmsExtended, string, CancellationToken)"/>
	/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API</seealso>
	public async Task<ActivityResponse<IEnumerable<T>>> GetV2Async<T>(
		string tableName,
		ServiceNowParmsExtended query,
		string? apiVersion = null,
		CancellationToken cancellationToken = default
		) where T : class
	{
		// The instruments carry no tags: a per-call identifier would mint a new series for every measurement
		_activeGetRecordsV2.Add(1); // Increment active counter
		_getRecordsV2Count.Add(1); // Increment run counter
		try
		{
			ArgumentNullException.ThrowIfNull(query);

			// Copy the caller's query parameters onto the outgoing request parameters
			ServiceNowParmsExtended queryParams = new()
			{
				Fields = ["sys_id", "number", "short_description", "description", "state"],
			};
			PopulateHttpParams(query, queryParams);

			try
			{
				List<T> response = await _serviceNowHttpClient.QueryAsync<T>(tableName, queryParams, apiVersion, cancellationToken)
										.ToListAsync(cancellationToken).ConfigureAwait(false);

				return new()
				{
					Code = ActivityCode.Success,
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
					Code = ActivityCode.Failure,
					Error = $"ServiceNow API error: Status Code = {apiEx.StatusCode}, Message = {apiEx.Message}"
				};
			}
		}
		catch (Exception ex)
		{
			_getRecordsV2FailureCount.Add(1); // Increment failure counter
			_logger?.LogException(ex.Message, ex); // Log exception for diagnostics
			throw new DurableTaskFailureException(ex.Message, ex); // Rethrow for Durable Task
		}
		finally
		{
			_activeGetRecordsV2.Add(-1); // Decrement active counter
		}
	}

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
	/// Retrieves a single record from the specified ServiceNow table by sys_id using a strongly-typed response DTO.
	/// Tracks telemetry for execution and failures, and copies the caller's query parameters onto the request parameters.
	/// </summary>
	/// <typeparam name="TResp">The type of the response DTO representing a ServiceNow record. Must be a reference type.</typeparam>
	/// <param name="tableName">Name of the ServiceNow table to query.</param>
	/// <param name="sysId">The sys_id of the record to retrieve.</param>
	/// <param name="query">Optional query parameters for customizing the API call.</param>
	/// <param name="apiVersion">ServiceNow API version, or <see langword="null"/> to use the default version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// An <see cref="ActivityResponse{TResp}"/> containing the record deserialized as <typeparamref name="TResp"/>, or a not-found response if the record does not exist.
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
	/// ActivityResponse&lt;IncidentResponse&gt; response = await activities.GetV2Async&lt;IncidentResponse&gt;("incident", "sys_id_value");
	/// if (response.Code == ActivityCode.Success) { /* use response.Data */ }
	/// </code>
	/// </example>
	/// <seealso cref="IServiceNowTableApiActivities.GetV2Async{TResp}(string, string, ServiceNowParms, string, CancellationToken)"/>
	/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API</seealso>
	public async Task<ActivityResponse<TResp>> GetV2Async<TResp>(
		string tableName,
		string sysId,
		ServiceNowParms? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default)
		where TResp : class
	{
		// The instruments carry no tags: a per-call identifier would mint a new series for every measurement
		// Increment active and run counters for telemetry
		_activeGetRecordByIdV2.Add(1);
		_getRecordByIdV2Count.Add(1);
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
				// Call ServiceNow API to get the record by sys_id, using versioned or default endpoint
				using ApiResponse<TResp> response = apiVersion is not null
					? await _serviceNowHttpClient.GetAsync<TResp>(tableName, sysId, apiVersion, queryParams, cancellationToken).ConfigureAwait(false)
					: await _serviceNowHttpClient.GetAsync<TResp>(tableName, sysId, queryParams, cancellationToken).ConfigureAwait(false);

				if (response.IsSuccessStatusCode && response.Content is not null)
				{
					// Return success with record data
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
				_getRecordByIdV2FailureCount.Add(1);
				// Return failure with error details
				return new()
				{
					Code = ActivityCode.Failure,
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
					Code = ActivityCode.Failure,
					Error = $"ServiceNow API error: Status Code = {apiEx.StatusCode}, Message = {apiEx.Message}"
				};
			}
		}
		catch (Exception ex)
		{
			// Increment failure counter and log exception for diagnostics
			_getRecordByIdV2FailureCount.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter for telemetry
			_activeGetRecordByIdV2.Add(-1);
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
