// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.DTFx.Activities.Http.Internal;

/// <summary>
/// Internal implementation of JSON-based HTTP activities for DTFx orchestrations.
/// </summary>
/// <remarks>
/// Implements GET, POST, PUT, PATCH, and DELETE operations with OpenTelemetry metrics, error handling, and JMESPath content extraction.
/// </remarks>
/// <seealso cref="IJsonHttpActivities"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the DTFx runtime and used as the implementation of IJsonHttpActivities, so it is not actually unused.")]
internal sealed class JsonHttpActivities : IJsonHttpActivities
{
	/// <summary>
	/// The most characters of an error response body that go into the message of the failure raised by <see cref="JsonHttpRequestOptions.OnErrorRaiseException"/>.
	/// </summary>
	/// <remarks>The message is stored in the orchestration history, so a large or sensitive body is cut here; <see cref="JsonHttpRequestOptions.OnErrorReturnContent"/> returns the whole body instead.</remarks>
	internal const int MAX_ERROR_BODY_LENGTH = 1024;

	/// <summary>
	/// The text that ends an error body that was cut to <see cref="MAX_ERROR_BODY_LENGTH"/> characters.
	/// </summary>
	private const string TRUNCATED_MARKER = "...(truncated)";

	#region Meters
	/// <summary>
	/// Meter instance for telemetry metrics collection.
	/// </summary>
	private readonly Meter _meterV1;
	#endregion

	#region Meter V1 Counters
	/// <summary>
	/// Counter for tracking the number of GET requests.
	/// </summary>
	private readonly Counter<long> _getCountV1;
	/// <summary>
	/// Counter for tracking GET request failures.
	/// </summary>
	private readonly Counter<long> _getFailureCountV1;
	/// <summary>
	/// UpDownCounter for tracking active GET requests.
	/// </summary>
	private readonly UpDownCounter<long> _activeGetV1;

	/// <summary>
	/// Counter for tracking the number of POST requests.
	/// </summary>
	private readonly Counter<long> _postCountV1;
	/// <summary>
	/// Counter for tracking POST request failures.
	/// </summary>
	private readonly Counter<long> _postFailureCountV1;
	/// <summary>
	/// UpDownCounter for tracking active POST requests.
	/// </summary>
	private readonly UpDownCounter<long> _activePostV1;

	/// <summary>
	/// Counter for tracking the number of PUT requests.
	/// </summary>
	private readonly Counter<long> _putCountV1;
	/// <summary>
	/// Counter for tracking PUT request failures.
	/// </summary>
	private readonly Counter<long> _putFailureCountV1;
	/// <summary>
	/// UpDownCounter for tracking active PUT requests.
	/// </summary>
	private readonly UpDownCounter<long> _activePutV1;

	/// <summary>
	/// Counter for tracking the number of PATCH requests.
	/// </summary>
	private readonly Counter<long> _patchCountV1;
	/// <summary>
	/// Counter for tracking PATCH request failures.
	/// </summary>
	private readonly Counter<long> _patchFailureCountV1;
	/// <summary>
	/// UpDownCounter for tracking active PATCH requests.
	/// </summary>
	private readonly UpDownCounter<long> _activePathV1;

	/// <summary>
	/// Counter for tracking the number of DELETE requests.
	/// </summary>
	private readonly Counter<long> _deleteCountV1;
	/// <summary>
	/// Counter for tracking DELETE request failures.
	/// </summary>
	private readonly Counter<long> _deleteFailureCountV1;
	/// <summary>
	/// UpDownCounter for tracking active DELETE requests.
	/// </summary>
	private readonly UpDownCounter<long> _activeDeleteV1;
	#endregion

	/// <summary>
	/// The HTTP client used for making JSON-based API requests.
	/// </summary>
	private readonly IJsonHttpClient _httpClient;
	/// <summary>
	/// The JMESPath engine that evaluates a request's path expression, so a function the host registered applies.
	/// </summary>
	private readonly IJmesPathEngine _jmesPathEngine;
	/// <summary>
	/// Optional logger for recording errors and diagnostics.
	/// </summary>
	private readonly ILogger<JsonHttpActivities>? _logger;

	/// <summary>
	/// A client method for a request without a body.
	/// </summary>
	/// <param name="path">The API endpoint path for the HTTP request.</param>
	/// <param name="query">Optional query parameters as key-value pairs.</param>
	/// <param name="headers">Optional HTTP headers as key-value pairs.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The HTTP response message from the API call.</returns>
	private delegate Task<HttpResponseMessage> HttpClientCall(string path, IDictionary<string, string>? query = null,
																IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// A client method for a request with a JSON body.
	/// </summary>
	/// <param name="path">The API endpoint path for the HTTP request.</param>
	/// <param name="body">The JSON body of the request.</param>
	/// <param name="query">Optional query parameters as key-value pairs.</param>
	/// <param name="headers">Optional HTTP headers as key-value pairs.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The HTTP response message from the API call.</returns>
	private delegate Task<HttpResponseMessage> HttpClientBodyCall(string path, JsonNode body, IDictionary<string, string>? query = null,
																	IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Initializes a new instance of JsonHttpActivities with required dependencies
	/// and sets up comprehensive telemetry meters for all HTTP operations.
	/// </summary>
	/// <param name="httpClient">The JSON HTTP client for executing API requests.</param>
	/// <param name="jmesPathEngine">The JMESPath engine that evaluates the path expression of a request.</param>
	/// <param name="logger">Optional logger for error and diagnostic information.</param>
	/// <param name="meterFactory">Optional meter factory for creating telemetry meters.</param>
	public JsonHttpActivities(
		IJsonHttpClient httpClient,
		IJmesPathEngine jmesPathEngine,
		ILogger<JsonHttpActivities>? logger,
		IMeterFactory? meterFactory
		)
	{
		ArgumentNullException.ThrowIfNull(jmesPathEngine);
		_httpClient = httpClient;
		_jmesPathEngine = jmesPathEngine;
		_logger = logger;
		// Create or use shared meter for telemetry
		_meterV1 = meterFactory?.Create(DTFxMeter.Instance.Name, "V1") ?? DTFxMeter.Instance;
		_getCountV1 = _meterV1.CreateCounter<long>("activity.json_http_get.runs");
		_getFailureCountV1 = _meterV1.CreateCounter<long>("activity.json_http_get.failures");
		_activeGetV1 = _meterV1.CreateUpDownCounter<long>("activity.json_http_get.active");

		_postCountV1 = _meterV1.CreateCounter<long>("activity.json_http_post.runs");
		_postFailureCountV1 = _meterV1.CreateCounter<long>("activity.json_http_post.failures");
		_activePostV1 = _meterV1.CreateUpDownCounter<long>("activity.json_http_post.active");

		_putCountV1 = _meterV1.CreateCounter<long>("activity.json_http_put.runs");
		_putFailureCountV1 = _meterV1.CreateCounter<long>("activity.json_http_put.failures");
		_activePutV1 = _meterV1.CreateUpDownCounter<long>("activity.json_http_put.active");

		_patchCountV1 = _meterV1.CreateCounter<long>("activity.json_http_patch.runs");
		_patchFailureCountV1 = _meterV1.CreateCounter<long>("activity.json_http_patch.failures");
		_activePathV1 = _meterV1.CreateUpDownCounter<long>("activity.json_http_patch.active");

		_deleteCountV1 = _meterV1.CreateCounter<long>("activity.json_http_delete.runs");
		_deleteFailureCountV1 = _meterV1.CreateCounter<long>("activity.json_http_delete.failures");
		_activeDeleteV1 = _meterV1.CreateUpDownCounter<long>("activity.json_http_delete.active");
	}

	/// <summary>
	/// Executes an HTTP operation with comprehensive error handling, telemetry tracking,
	/// and response processing including JMESPath evaluation and content options.
	/// </summary>
	/// <param name="send">The client method of the verb for a request without a body.</param>
	/// <param name="sendWithBody">The client method of the verb for a request with a body.</param>
	/// <param name="request">The JSON HTTP request configuration with path, body, and options.</param>
	/// <param name="startCounter">Telemetry counter for tracking operation starts.</param>
	/// <param name="failureCounter">Telemetry counter for tracking operation failures.</param>
	/// <param name="activeCounter">Telemetry counter for tracking active operations.</param>
	/// <returns>A JSON HTTP response with status, headers, and processed content.</returns>
	/// <exception cref="DurableTaskFailureException">Thrown when the operation fails (including a request body that is not JSON) or HTTP error handling is enabled; an error status raises it with the status code and the response body, cut to <see cref="MAX_ERROR_BODY_LENGTH"/> characters. This exception is used to propagate HTTP and orchestration errors in a consistent, serializable manner for Durable Task Framework workflows. See <see href="https://github.com/Azure/durabletask">Durable Task Framework documentation</see> for orchestration error handling best practices.</exception>
	private async Task<JsonHttpResponseV1> ExecuteAsync(HttpClientCall send,
		HttpClientBodyCall sendWithBody,
		JsonHttpRequestV1 request,
		Counter<long> startCounter,
		Counter<long> failureCounter,
		UpDownCounter<long> activeCounter)
	{
		// Increment active and start counters for telemetry; the instruments carry no tags, since a per-call identifier would mint a new series for every measurement
		activeCounter.Add(1);
		startCounter.Add(1);

		try
		{
			// Parse the request body if present. Inside the try so a body that is not JSON is counted, wrapped and balanced like any other failure
			JsonNode? body = request.Body is null ? null : JsonNode.Parse(request.Body.ToString());

			// Execute the HTTP client function and get the response
			using HttpResponseMessage response = await (body is null
				? send(request.Path, request.Query, request.Headers)
				: sendWithBody(request.Path, body, request.Query, request.Headers)).ConfigureAwait(false);
			// Create a response record with status and headers
			JsonHttpResponseV1 responseRecord = new(response.StatusCode, Headers: response.Headers.ToDictionary());

			// If the response is successful, process the content unless SkipContent is set
			if (response.IsSuccessStatusCode)
			{
				if ((request.Options & JsonHttpRequestOptions.SkipContent) == 0)
				{
					string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
					// If a JMESPath expression is provided, evaluate it on the content (there is nothing to evaluate on an empty body)
					if (!string.IsNullOrWhiteSpace(content) && !string.IsNullOrWhiteSpace(request.PathExpression))
					{
						content = _jmesPathEngine.Parse(request.PathExpression).EvaluateJson(content);
					}
					// Parse the content as JSON and add to the response; a success without content (204, or 200 with no body) leaves Content null
					if (!string.IsNullOrWhiteSpace(content))
					{
						responseRecord = responseRecord with { Content = JToken.Parse(content) };
					}
				}
			}
			// If error handling option is set to raise exception, throw on error
			else if ((request.Options & JsonHttpRequestOptions.OnErrorRaiseException) == JsonHttpRequestOptions.OnErrorRaiseException)
			{
				string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
				// The body goes into the orchestration history with the failure, so it is capped
				string excerpt = content.Length > MAX_ERROR_BODY_LENGTH ? string.Concat(content.AsSpan(0, MAX_ERROR_BODY_LENGTH), TRUNCATED_MARKER) : content;
				throw new DurableTaskFailureException(string.Create(CultureInfo.InvariantCulture, $"The request failed with HTTP status {(int)response.StatusCode} ({response.StatusCode}): {excerpt}"));
			}
			// If error handling option is set to return raw content, add it to the response
			else if ((request.Options & JsonHttpRequestOptions.OnErrorReturnContent) == JsonHttpRequestOptions.OnErrorReturnContent)
			{
				string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
				responseRecord = responseRecord with { RawContent = content };
			}
			// Return the processed response record
			return responseRecord;
		}
		catch (DurableTaskFailureException ex)
		{
			// Already shaped for the orchestration (the failure an error status raises): count and log it, but never wrap it a second time
			failureCounter.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw;
		}
		catch (Exception ex)
		{
			// Increment failure counter and log the exception
			failureCounter.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter after operation completes
			activeCounter.Add(-1);
		}
	}

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> DeleteV1Async(JsonHttpRequestV1 request)
		=> ExecuteAsync(_httpClient.DeleteAsync, _httpClient.DeleteAsync, request, _deleteCountV1, _deleteFailureCountV1, _activeDeleteV1);

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> GetV1Async(JsonHttpRequestV1 request)
		=> ExecuteAsync(_httpClient.GetAsync, _httpClient.GetAsync, request, _getCountV1, _getFailureCountV1, _activeGetV1);

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> PatchV1Async(JsonHttpRequestV1 request)
		=> ExecuteAsync(_httpClient.PatchAsync, _httpClient.PatchAsync, request, _patchCountV1, _patchFailureCountV1, _activePathV1);

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> PostV1Async(JsonHttpRequestV1 request)
		=> ExecuteAsync(_httpClient.PostAsync, _httpClient.PostAsync, request, _postCountV1, _postFailureCountV1, _activePostV1);

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> PutV1Async(JsonHttpRequestV1 request)
		=> ExecuteAsync(_httpClient.PutAsync, _httpClient.PutAsync, request, _putCountV1, _putFailureCountV1, _activePutV1);
}
