// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Internal;

/// <summary>
/// Implements ServiceNow Table API steps for workflows with telemetry-enabled CRUD operations.
/// </summary>
/// <remarks>
/// <para>
/// Provides query, create, update, replace, and delete operations for ServiceNow tables. Integrates OpenTelemetry for metrics and error tracking.
/// </para>
/// </remarks>
/// <seealso cref="IServiceNowTableApiSteps"/>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API Documentation</seealso>
[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Catching general exceptions is required to ensure all ServiceNow API failures are logged and surfaced as StepFailureException for reliable workflow error propagation. This is a deliberate design choice for workflow safety and observability.")]
internal sealed partial class ServiceNowTableApiSteps : IServiceNowTableApiSteps
{
	#region Meters
	/// <summary>
	/// Meter instance for telemetry (metrics collection).
	/// Used to create counters and up/down counters for step monitoring.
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
	/// Logger for step execution details. Used for diagnostics and error reporting.
	/// </summary>
	private readonly ILogger<ServiceNowTableApiSteps>? _logger;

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

	private static void PopulateHttpParams(ServiceNowParms query, ServiceNowParms queryParams)
	{
		// Map all relevant fields from the caller-supplied params onto the effective HTTP params
		queryParams.ExcludeReferenceLink = query.ExcludeReferenceLink;
		queryParams.InputUsesDisplayValue = query.InputUsesDisplayValue;

		queryParams.QueryNoDomain = query.QueryNoDomain ?? queryParams.QueryNoDomain ?? _defaultServiceNowParms.QueryNoDomain;
		queryParams.View = query.View ?? queryParams.View ?? _defaultServiceNowParms.View;
		queryParams.Fields = query.Fields ?? queryParams.Fields ?? _defaultServiceNowParms.Fields;
		queryParams.DisplayValuePreference = query.DisplayValuePreference ?? queryParams.DisplayValuePreference ?? ServiceNowEnums.DisplayValuePreference.True;

		if (query is ServiceNowParmsExtended parmsExtended
			&& queryParams is ServiceNowParmsExtended queryParamsExtended)
		{
			queryParamsExtended.Limit = parmsExtended.Limit;
			queryParamsExtended.Offset = parmsExtended.Offset;
			queryParamsExtended.NoCount = parmsExtended.NoCount;
			queryParamsExtended.QueryCategory = parmsExtended.QueryCategory;
			queryParamsExtended.SuppressPaginationHeader = parmsExtended.SuppressPaginationHeader;
			queryParamsExtended.QueryString = parmsExtended.QueryString;
		}
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowTableApiSteps"/> class with required dependencies.
	/// Sets up telemetry metrics for monitoring all ITSM operations.
	/// </summary>
	/// <param name="serviceNowHttpClient">The HTTP client for ServiceNow API communication.</param>
	/// <param name="logger">Optional logger for recording step execution details.</param>
	/// <param name="meterFactory">Optional meter factory for creating telemetry metrics.</param>
	public ServiceNowTableApiSteps(
		IServiceNowTableApiClient serviceNowHttpClient,
		ILogger<ServiceNowTableApiSteps>? logger,
		IMeterFactory? meterFactory
		)
	{
		_logger = logger;
		_serviceNowHttpClient = serviceNowHttpClient;
		// Use provided meter factory or fallback to shared instance
		_meterV1 = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

		// Initialize V1 Table API counters and meters for telemetry
		_deleteRecordV1Count = _meterV1.CreateCounter<long>("step.servicenow_table_api.delete_record_v1.runs");
		_deleteRecordV1FailureCount = _meterV1.CreateCounter<long>("step.servicenow_table_api.delete_record_v1.failures");
		_activeDeleteRecordV1 = _meterV1.CreateUpDownCounter<long>("step.servicenow_table_api.delete_record_v1.active");

		// Initialize V2 Table API counters and meters for telemetry
		_getRecordsV2Count = _meterV1.CreateCounter<long>("step.servicenow_table_api.get_records_v2.runs");
		_getRecordsV2FailureCount = _meterV1.CreateCounter<long>("step.servicenow_table_api.get_records_v2.failures");
		_activeGetRecordsV2 = _meterV1.CreateUpDownCounter<long>("step.servicenow_table_api.get_records_v2.active");

		_createRecordV2Count = _meterV1.CreateCounter<long>("step.servicenow_table_api.create_record_v2.runs");
		_createRecordV2FailureCount = _meterV1.CreateCounter<long>("step.servicenow_table_api.create_record_v2.failures");
		_activeCreateRecordV2 = _meterV1.CreateUpDownCounter<long>("step.servicenow_table_api.create_record_v2.active");

		_getRecordByIdV2Count = _meterV1.CreateCounter<long>("step.servicenow_table_api.get_record_by_id_v2.runs");
		_getRecordByIdV2FailureCount = _meterV1.CreateCounter<long>("step.servicenow_table_api.get_record_by_id_v2.failures");
		_activeGetRecordByIdV2 = _meterV1.CreateUpDownCounter<long>("step.servicenow_table_api.get_record_by_id_v2.active");

		_updateRecordV2Count = _meterV1.CreateCounter<long>("step.servicenow_table_api.update_record_v2.runs");
		_updateRecordV2FailureCount = _meterV1.CreateCounter<long>("step.servicenow_table_api.update_record_v2.failures");
		_activeUpdateRecordV2 = _meterV1.CreateUpDownCounter<long>("step.servicenow_table_api.update_record_v2.active");

		_replaceRecordV2Count = _meterV1.CreateCounter<long>("step.servicenow_table_api.replace_record_v2.runs");
		_replaceRecordV2FailureCount = _meterV1.CreateCounter<long>("step.servicenow_table_api.replace_record_v2.failures");
		_activeReplaceRecordV2 = _meterV1.CreateUpDownCounter<long>("step.servicenow_table_api.replace_record_v2.active");
	}

	/// <summary>
	/// Deletes a record from the specified ServiceNow table by sys_id using the Table API.
	/// Tracks telemetry for execution and failures.
	/// </summary>
	/// <param name="tableName">Name of the ServiceNow table containing the record.</param>
	/// <param name="sysId">The sys_id of the record to delete.</param>
	/// <param name="apiVersion">ServiceNow API version (default: "v2").</param>
	/// <returns>A <see cref="StepResponse{T}"/> indicating success, not found, or failure.</returns>
	/// <exception cref="StepFailureException">Thrown when the ServiceNow API call fails or an unexpected error occurs.</exception>
	/// <example>
	/// <code>
	/// var response = await steps.DeleteRecordV1Async("incident", "sys_id_value");
	/// if (response.Code == StepCode.Success &amp;&amp; response.Data) { /* record deleted */ }
	/// </code>
	/// </example>
	/// <remarks>
	/// <para>
	/// Increments counters for telemetry and handles error logging and propagation.
	/// </para>
	/// </remarks>
	/// <seealso cref="IServiceNowTableApiSteps.DeleteRecordV1Async"/>
	/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API</seealso>
	public async Task<StepResponse<bool>> DeleteRecordV1Async(
		string tableName,
		string sysId,
		string apiVersion = "v2"
	)
	{
		// Increment active and run counters for telemetry
		_activeDeleteRecordV1.Add(1);
		_deleteRecordV1Count.Add(1);
		try
		{
			// Call ServiceNow API to delete the record by sys_id
			using ApiResponse<Dictionary<string, string>> response = await _serviceNowHttpClient.DeleteAsync<Dictionary<string, string>>(tableName, sysId, apiVersion).ConfigureAwait(false);
			if (response.IsSuccessStatusCode)
			{
				// Return success if record was deleted
				return new()
				{
					Code = StepCode.Success,
					Data = true
				};
			}
			else if (response.StatusCode == HttpStatusCode.NotFound)
			{
				// Record not found
				return new() { Code = StepCode.NotFound, Data = false };
			}
			_deleteRecordV1FailureCount.Add(1);
			// Return failure with error details
			return new()
			{
				Code = StepCode.Failure,
				Data = false,
				Error = $"Failed to delete record {sysId} from {tableName}. Status code: {response.StatusCode}"
			};
		}
		catch (Exception ex)
		{
			// Increment failure counter and log exception for diagnostics
			_deleteRecordV1FailureCount.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new StepFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter for telemetry
			_activeDeleteRecordV1.Add(-1);
		}
	}
}
