// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http.Internal;

/// <summary>
/// Internal implementation of JSON-based HTTP steps for workflows.
/// </summary>
/// <remarks>
/// Implements GET, POST, PUT, PATCH, and DELETE operations with OpenTelemetry metrics, error handling, and JMESPath content extraction.
/// </remarks>
/// <seealso cref="IJsonHttpSteps"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the Workflow runtime and used as the implementation of IJsonHttpSteps, so it is not actually unused.")]
internal sealed class JsonHttpSteps : IJsonHttpSteps
{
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
	private readonly UpDownCounter<long> _activePatchV1;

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
	private readonly ILogger<JsonHttpSteps>? _logger;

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
	/// Initializes a new instance of JsonHttpSteps with required dependencies
	/// and sets up comprehensive telemetry meters for all HTTP operations.
	/// </summary>
	/// <param name="httpClient">The JSON HTTP client for executing API requests.</param>
	/// <param name="jmesPathEngine">The JMESPath engine that evaluates the path expression of a request.</param>
	/// <param name="logger">Optional logger for error and diagnostic information.</param>
	/// <param name="meterFactory">Optional meter factory for creating telemetry meters.</param>
	public JsonHttpSteps(
		IJsonHttpClient httpClient,
		IJmesPathEngine jmesPathEngine,
		ILogger<JsonHttpSteps>? logger,
		IMeterFactory? meterFactory
		)
	{
		ArgumentNullException.ThrowIfNull(jmesPathEngine);
		_httpClient = httpClient;
		_jmesPathEngine = jmesPathEngine;
		_logger = logger;
		// Create or use shared meter for telemetry
		_meterV1 = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
		_getCountV1 = _meterV1.CreateCounter<long>("step.json_http_get.runs");
		_getFailureCountV1 = _meterV1.CreateCounter<long>("step.json_http_get.failures");
		_activeGetV1 = _meterV1.CreateUpDownCounter<long>("step.json_http_get.active");

		_postCountV1 = _meterV1.CreateCounter<long>("step.json_http_post.runs");
		_postFailureCountV1 = _meterV1.CreateCounter<long>("step.json_http_post.failures");
		_activePostV1 = _meterV1.CreateUpDownCounter<long>("step.json_http_post.active");

		_putCountV1 = _meterV1.CreateCounter<long>("step.json_http_put.runs");
		_putFailureCountV1 = _meterV1.CreateCounter<long>("step.json_http_put.failures");
		_activePutV1 = _meterV1.CreateUpDownCounter<long>("step.json_http_put.active");

		_patchCountV1 = _meterV1.CreateCounter<long>("step.json_http_patch.runs");
		_patchFailureCountV1 = _meterV1.CreateCounter<long>("step.json_http_patch.failures");
		_activePatchV1 = _meterV1.CreateUpDownCounter<long>("step.json_http_patch.active");

		_deleteCountV1 = _meterV1.CreateCounter<long>("step.json_http_delete.runs");
		_deleteFailureCountV1 = _meterV1.CreateCounter<long>("step.json_http_delete.failures");
		_activeDeleteV1 = _meterV1.CreateUpDownCounter<long>("step.json_http_delete.active");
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
	/// <param name="cancellationToken">A token combined with <see cref="JsonHttpRequestV1.Timeout"/>, if set, so either one ends the request.</param>
	/// <returns>A JSON HTTP response with status, headers, and processed content.</returns>
	/// <exception cref="StepFailureException">Thrown when the operation fails or HTTP error handling is enabled. This exception is used to propagate HTTP and workflow errors in a consistent, serializable manner: it is the one step exception that travels out through the dispatch middleware chain, so the workflow observes the failure detail this step declares rather than a detail derived from an arbitrary exception type.</exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled; a <see cref="JsonHttpRequestV1.Timeout"/> that elapses on its own is a <see cref="StepFailureException"/>.</exception>
	private async Task<JsonHttpResponseV1> ExecuteAsync(HttpClientCall send,
		HttpClientBodyCall sendWithBody,
		JsonHttpRequestV1 request,
		Counter<long> startCounter,
		Counter<long> failureCounter,
		UpDownCounter<long> activeCounter,
		CancellationToken cancellationToken)
	{
		// Increment active and start counters for telemetry
		activeCounter.Add(1);
		startCounter.Add(1);

		// Take a detached copy of the request body: the node belongs to the request record, and a JsonNode may
		// only ever have one parent, so handing the original straight to the HTTP call would tie its lifetime
		// to whatever that call attaches it to.
		JsonNode? body = request.Body?.DeepClone();

		// A per-request Timeout is combined with the caller's own token rather than replacing it, so either one
		// ending the wait cancels the request; with no Timeout configured, the caller's token is used directly and
		// no extra CancellationTokenSource is created.
		using CancellationTokenSource? timeoutSource = request.Timeout is { } timeout
			? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
			: null;
		if (timeoutSource is not null)
		{
			timeoutSource.CancelAfter(request.Timeout!.Value);
		}

		CancellationToken effectiveToken = timeoutSource?.Token ?? cancellationToken;
		try
		{
			ThrowIfPathLeavesBaseAddress(request.Path);

			// Execute the HTTP client function and get the response
			using HttpResponseMessage response = await (body is null
				? send(request.Path, request.Query, request.Headers, effectiveToken)
				: sendWithBody(request.Path, body, request.Query, request.Headers, effectiveToken)).ConfigureAwait(false);
			// Create a response record with status and headers
			JsonHttpResponseV1 responseRecord = new(response.StatusCode, Headers: response.Headers.ToDictionary());

			// If the response is successful, process the content unless SkipContent is set
			if (response.IsSuccessStatusCode)
			{
				if ((request.Options & JsonHttpRequestOptions.SkipContent) == 0)
				{
					string content = await response.Content.ReadAsStringAsync(effectiveToken).ConfigureAwait(false);
					// If a JMESPath expression is provided, evaluate it on the content (an empty body has nothing to evaluate)
					if (!string.IsNullOrWhiteSpace(content) && !string.IsNullOrWhiteSpace(request.PathExpression))
					{
						effectiveToken.ThrowIfCancellationRequested();
						content = _jmesPathEngine.Parse(request.PathExpression).EvaluateJson(content);
					}
					// A successful response without a body (204, or 200 with no content) has no content; anything else is parsed as JSON
					responseRecord = responseRecord with { Content = string.IsNullOrWhiteSpace(content) ? null : JsonNode.Parse(content) };
				}
			}
			// If error handling option is set to raise exception, throw on error
			else if ((request.Options & JsonHttpRequestOptions.OnErrorRaiseException) == JsonHttpRequestOptions.OnErrorRaiseException)
			{
				string content = await response.Content.ReadAsStringAsync(effectiveToken).ConfigureAwait(false);
				throw new StepFailureException(content, failureDetails: null);
			}
			// If error handling option is set to return raw content, add it to the response
			else if ((request.Options & JsonHttpRequestOptions.OnErrorReturnContent) == JsonHttpRequestOptions.OnErrorReturnContent)
			{
				string content = await response.Content.ReadAsStringAsync(effectiveToken).ConfigureAwait(false);
				responseRecord = responseRecord with { RawContent = content };
			}
			// Return the processed response record
			return responseRecord;
		}
		// A cancellation requested through the step's own token is the dispatcher's signal (a lost lease, a pump abort or an
		// attempt timeout) and must reach it as a cancellation, not as a step failure. The filter keeps a timeout that did not
		// come from that token (for example the HTTP client's own) a genuine step failure.
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			// Increment failure counter and log the exception
			failureCounter.Add(1);
			_logger?.LogException(ex.Message, ex);
			throw new StepFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter after operation completes
			activeCounter.Add(-1);
		}
	}

	/// <summary>
	/// Refuses a request path that is not a relative path under the base address of the client.
	/// </summary>
	/// <param name="path">The path of the request.</param>
	/// <exception cref="StepFailureException">
	/// Thrown when <paramref name="path"/> carries a scheme, starts with <c>//</c> or has a <c>..</c> segment. The message does not
	/// repeat the path, which can carry a token and is persisted in the workflow history.
	/// </exception>
	private static void ThrowIfPathLeavesBaseAddress(string path)
	{
		if (path.Contains("://", StringComparison.Ordinal)
			|| path.StartsWith("//", StringComparison.Ordinal)
			|| path.Split('/', '\\').Contains("..", StringComparer.Ordinal))
		{
			throw new StepFailureException(
				"JsonHttpRequestV1.Path must be a path relative to the base address of the client, without a scheme, a leading '//' or a '..' segment.",
				failureDetails: null);
		}
	}

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> DeleteV1Async(JsonHttpRequestV1 request, CancellationToken cancellationToken = default)
		=> ExecuteAsync(_httpClient.DeleteAsync, _httpClient.DeleteAsync, request, _deleteCountV1, _deleteFailureCountV1, _activeDeleteV1, cancellationToken);

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> GetV1Async(JsonHttpRequestV1 request, CancellationToken cancellationToken = default)
		=> ExecuteAsync(_httpClient.GetAsync, _httpClient.GetAsync, request, _getCountV1, _getFailureCountV1, _activeGetV1, cancellationToken);

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> PatchV1Async(JsonHttpRequestV1 request, CancellationToken cancellationToken = default)
		=> ExecuteAsync(_httpClient.PatchAsync, _httpClient.PatchAsync, request, _patchCountV1, _patchFailureCountV1, _activePatchV1, cancellationToken);

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> PostV1Async(JsonHttpRequestV1 request, CancellationToken cancellationToken = default)
		=> ExecuteAsync(_httpClient.PostAsync, _httpClient.PostAsync, request, _postCountV1, _postFailureCountV1, _activePostV1, cancellationToken);

	/// <inheritdoc/>
	public Task<JsonHttpResponseV1> PutV1Async(JsonHttpRequestV1 request, CancellationToken cancellationToken = default)
		=> ExecuteAsync(_httpClient.PutAsync, _httpClient.PutAsync, request, _putCountV1, _putFailureCountV1, _activePutV1, cancellationToken);
}
