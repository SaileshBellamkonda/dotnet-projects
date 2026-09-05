// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Internal;

/// <summary>
/// Implements ServiceNow Import API activities for DTFx orchestrations.
/// </summary>
/// <remarks>
/// Retrieves and posts records to ServiceNow import sets with OpenTelemetry tracking. All errors logged and surfaced as <see cref="DurableTaskFailureException"/>.
/// </remarks>
/// <seealso cref="IServiceNowImportApiActivities"/>
/// <example>
/// <code>
/// // Example usage in a DTFx orchestration, through the activity client
/// IServiceNowImportApiActivities importApi = context.CreateClient&lt;IServiceNowImportApiActivities&gt;();
/// ActivityResponse&lt;ServiceNowImportSetResponse&gt; response =
///     await importApi.GetV2Async("u_custom_table", "1234567890abcdef").ConfigureAwait(true);
/// if (response.Code == ActivityCode.Success)
/// {
///     // Process import set data
/// }
/// </code>
/// </example>
[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Catching general exceptions is required to ensure all ServiceNow API errors are logged and surfaced as DurableTaskFailureException, preserving DTFx orchestration reliability and observability. See remarks in class documentation for error handling rationale.")]
internal sealed class ServiceNowImportApiActivities : IServiceNowImportApiActivities
{
	#region Meters
	/// <summary>
	/// The diagnostics meter for tracking ServiceNow Import API activity metrics.
	/// </summary>
	private readonly Meter _meterV1;
	#endregion

	#region Meter V1 Counters
	/// <summary>
	/// Counter for total <see cref="GetV2Async"/> executions.
	/// <para>See <see cref="Counter{T}"/>.</para>
	/// </summary>
	private readonly Counter<long> _getV2Count;

	/// <summary>
	/// Counter for <see cref="GetV2Async"/> failures.
	/// <para>See <see cref="Counter{T}"/>.</para>
	/// </summary>
	private readonly Counter<long> _getV2FailureCount;

	/// <summary>
	/// UpDownCounter for active <see cref="GetV2Async"/> operations.
	/// <para>See <see cref="UpDownCounter{T}"/>.</para>
	/// </summary>
	private readonly UpDownCounter<long> _activeGetV2;

	/// <summary>
	/// Counter for total <see cref="PostV2Async"/> executions.
	/// <para>See <see cref="Counter{T}"/>.</para>
	/// </summary>
	private readonly Counter<long> _postV2Count;

	/// <summary>
	/// Counter for <see cref="PostV2Async"/> failures.
	/// <para>See <see cref="Counter{T}"/>.</para>
	/// </summary>
	private readonly Counter<long> _postV2FailureCount;

	/// <summary>
	/// UpDownCounter for active <see cref="PostV2Async"/> operations.
	/// <para>See <see cref="UpDownCounter{T}"/>.</para>
	/// </summary>
	private readonly UpDownCounter<long> _activePostV2;

	#endregion

	/// <summary>
	/// Logger for activity execution details. Used for diagnostics and error reporting.
	/// <para>
	/// See <see cref="ILogger{TCategoryName}"/>.
	/// </para>
	/// </summary>
	private readonly ILogger<ServiceNowImportApiActivities>? _logger;

	/// <summary>
	/// ServiceNow HTTP client for API communication. All ServiceNow API calls are routed through this client.
	/// <para>
	/// See <see cref="IServiceNowImportApiClient"/>.
	/// </para>
	/// </summary>
	private readonly IServiceNowImportApiClient _serviceNowHttpClient;

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowImportApiActivities"/> class.
	/// Sets up logger, HTTP client, and telemetry meters/counters.
	/// </summary>
	/// <param name="serviceNowHttpClient">ServiceNow HTTP client for API calls. See <see cref="IServiceNowImportApiClient"/>.</param>
	/// <param name="logger">Logger for diagnostics. See <see cref="ILogger{TCategoryName}"/>.</param>
	/// <param name="meterFactory">Optional meter factory for telemetry. See <see cref="IMeterFactory"/>.</param>
	public ServiceNowImportApiActivities(
		IServiceNowImportApiClient serviceNowHttpClient,
		ILogger<ServiceNowImportApiActivities>? logger,
		IMeterFactory? meterFactory
		)
	{
		_logger = logger;
		_serviceNowHttpClient = serviceNowHttpClient;
		// Use provided meter factory or fallback to shared instance
		_meterV1 = meterFactory?.Create(DTFxMeter.Instance.Name, "V1") ?? DTFxMeter.Instance;

		// Initialize V1 counters for activity telemetry
		// Initialize V2 counters for activity telemetry
		_getV2Count = _meterV1.CreateCounter<long>("activity.servicenow_import_api.get_v2.runs");
		_getV2FailureCount = _meterV1.CreateCounter<long>("activity.servicenow_import_api.get_v2.failures");
		_activeGetV2 = _meterV1.CreateUpDownCounter<long>("activity.servicenow_import_api.get_v2.active");
		_postV2Count = _meterV1.CreateCounter<long>("activity.servicenow_import_api.post_v2.runs");
		_postV2FailureCount = _meterV1.CreateCounter<long>("activity.servicenow_import_api.post_v2.failures");
		_activePostV2 = _meterV1.CreateUpDownCounter<long>("activity.servicenow_import_api.post_v2.active");
	}

	/// <inheritdoc />
	public async Task<ActivityResponse<ServiceNowImportSetResponse>> GetV2Async(
		string stagingTableName,
		string sysId,
		string? apiVersion = null
	)
	{
		// The instruments carry no tags: a per-call identifier would mint a new series for every measurement
		_activeGetV2.Add(1); // Increment active counter
		_getV2Count.Add(1);  // Increment run counter
		try
		{
			// Call ServiceNow Import API to get the record by sys_id
			ApiResponse<ServiceNowImportSetResponse> response = string.IsNullOrWhiteSpace(apiVersion)
				? await _serviceNowHttpClient.GetAsync(stagingTableName, sysId).ConfigureAwait(false)
				: await _serviceNowHttpClient.GetAsync(stagingTableName, sysId, apiVersion).ConfigureAwait(false);

			if (response.IsSuccessStatusCode && response.Content?.Result is not null)
			{
				// Return success response: the REST client's response type is the activity's wire contract, so it is passed through as is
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
			// General failure
			_getV2FailureCount.Add(1);
			return new()
			{
				Code = ActivityCode.Failure,
				Error = $"Failed to get import set record {sysId} from {stagingTableName}. {DescribeFailure(response)}"
			};
		}
		catch (Exception ex)
		{
			// Track failure and log exception
			_getV2FailureCount.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter
			_activeGetV2.Add(-1);
		}
	}

	/// <inheritdoc />
	public async Task<ActivityResponse<ServiceNowImportSetResponse>> PostV2Async(
		string stagingTableName,
		IDictionary<string, object> record,
		string? apiVersion = null
	)
	{
		// The instruments carry no tags: a per-call identifier would mint a new series for every measurement
		_activePostV2.Add(1); // Increment active counter
		_postV2Count.Add(1);  // Increment run counter
		try
		{
			// Call ServiceNow Import API to post a new record
			ApiResponse<ServiceNowImportSetResponse> response = string.IsNullOrWhiteSpace(apiVersion)
				? await _serviceNowHttpClient.PostAsync(stagingTableName, record).ConfigureAwait(false)
				: await _serviceNowHttpClient.PostAsync(stagingTableName, apiVersion, record).ConfigureAwait(false);
			if (response.IsSuccessStatusCode && response.Content?.Result is not null)
			{
				// Return success response: the REST client's response type is the activity's wire contract, so it is passed through as is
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
			// General failure
			_postV2FailureCount.Add(1);
			return new()
			{
				Code = ActivityCode.Failure,
				Error = $"Failed to post import set record to {stagingTableName}. {DescribeFailure(response)}"
			};
		}
		catch (Exception ex)
		{
			// Track failure and log exception
			_postV2FailureCount.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter
			_activePostV2.Add(-1);
		}
	}

	/// <summary>
	/// Says why a response gave no result. A success status with a body that cannot be read is described by the reading error; any other
	/// response by its status.
	/// </summary>
	/// <param name="response">The response that is neither a result nor a missing record.</param>
	/// <returns>The reason, as the end of the failure text.</returns>
	/// <remarks>
	/// Only the messages of the reading error and of its cause are used: both are about the response. The exception also holds the request,
	/// with its headers and body, and the server's content; neither goes into the text.
	/// </remarks>
	private static string DescribeFailure(ApiResponse<ServiceNowImportSetResponse> response)
		=> response is { IsSuccessStatusCode: true, Error: { } error }
			? $"{error.Message} {error.InnerException?.Message}"
			: $"Status code: {response.StatusCode}";
}
