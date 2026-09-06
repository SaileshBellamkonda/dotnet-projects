// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Internal;

/// <summary>
/// Implements the ticket-dedup steps for ServiceNow: it reads the tickets of an assignment group through the Table API and closes a
/// duplicate by updating its record.
/// </summary>
/// <remarks>
/// <para>
/// Everything that is not ServiceNow specific (validation, the field set to fetch, the derived fields, the matching, the projection of the
/// result) is inherited from <see cref="TicketDedupStepsBase"/>. This class supplies only the three field names and the two Table API
/// calls.
/// </para>
/// <para>
/// A query reads one page of at most <see cref="PAGE_SIZE"/> rows at a time by offset, with <c>sysparm_no_count=true</c>, and stops at the
/// requested limit or at the first short page. It does not use <c>IServiceNowTableApiClient.QueryAsync</c>, which replaces any caller ordering
/// and pages by the <c>X-Total-Count</c> header. Every value is read as a string: reference fields come back as the referenced record's
/// display value or <c>sys_id</c> (<c>exclude_reference_link=true</c>), never as a link object.
/// </para>
/// <para>
/// The calls use the client's <c>GetRecordsAsync</c> and <c>UpdateRecordAsync</c> methods, whose result types read the
/// <c>{"result": ...}</c> envelope themselves. The generic <c>GetAsync&lt;T&gt;</c> and <c>UpdateAsync&lt;TReq, TResp&gt;</c> methods return the
/// unwrapped record instead, because the response transformer of <c>ServiceNow.Api.Client</c> removes the envelope for them; the transformer
/// deliberately leaves the six legacy methods enveloped, which these steps rely on.
/// </para>
/// <para>
/// A failed read is thrown as a <see cref="StepFailureException"/> so the step fails and the workflow reports the find as failed. A response with a
/// non-success HTTP status is thrown as an <see cref="InvalidOperationException"/> inside it, which the workflow does not retry: the HTTP layer already retried a status that may pass
/// (408, 429 and 5xx), and a second layer on top would multiply the attempts against a server that is struggling. A failure of the transport (a refused
/// connection, say) keeps its own type, which the workflow may retry. A failed update is thrown as an <see cref="InvalidOperationException"/> that the
/// base class turns into that ticket's <c>Failed</c> outcome. No exception message or log line carries a response body.
/// </para>
/// <para>
/// A timeout of the HTTP call (<see cref="HttpClient.Timeout"/>, which also bounds the HTTP retry sequence, <c>Retry-After</c> waits included) reaches these methods as an
/// <see cref="OperationCanceledException"/> whose token is not the step's. It is a cancellation only when the step's own token is cancelled; otherwise it is a failure. A query is thrown
/// as a <see cref="StepFailureException"/> that wraps a <see cref="TimeoutException"/>, which the engine classifies as transient, so the workflow retries the find; an update is thrown as a
/// <see cref="TimeoutException"/> that the base class turns into that ticket's <c>Failed</c> outcome, and the update may have been applied before the timeout.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every ServiceNow failure of a read must be counted, logged once and surfaced as a StepFailureException so the workflow can map it to a failed find; the update path rethrows to the base class, which records it as that ticket's outcome.")]
internal sealed class ServiceNowTicketDedupSteps : TicketDedupStepsBase
{
	/// <summary>The number of rows read per Table API request.</summary>
	internal const int PAGE_SIZE = 200;

	/// <summary>The Table API version the requests use.</summary>
	internal const string API_VERSION = "v2";

	private static readonly string[] _updateResponseFields = ["sys_id", "number"];

	private readonly IServiceNowTableApiClient _client;

	private readonly ILogger<ServiceNowTicketDedupSteps>? _logger;

	private readonly Meter _meter;

	private readonly Counter<long> _queryCount;

	private readonly Counter<long> _queryFailureCount;

	private readonly UpDownCounter<long> _activeQuery;

	private readonly Counter<long> _resolveCount;

	private readonly Counter<long> _resolveFailureCount;

	private readonly UpDownCounter<long> _activeResolve;

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowTicketDedupSteps"/> class.
	/// </summary>
	/// <param name="client">The ServiceNow Table API client.</param>
	/// <param name="ruleEngine">The JsonLogic engine that parses and applies the comparison rules.</param>
	/// <param name="logger">The logger, or <see langword="null"/> to log nothing.</param>
	/// <param name="meterFactory">The meter factory, or <see langword="null"/> to use the shared infrastructure meter.</param>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> or <paramref name="ruleEngine"/> is <see langword="null"/>.</exception>
	public ServiceNowTicketDedupSteps(
		IServiceNowTableApiClient client,
		IJsonLogicEngine ruleEngine,
		ILogger<ServiceNowTicketDedupSteps>? logger,
		IMeterFactory? meterFactory)
		: base(ruleEngine)
	{
		ArgumentNullException.ThrowIfNull(client);

		_client = client;
		_logger = logger;

		// The meter factory is optional; without one the shared instance is used. The instruments carry no tags: a ticket, a group or an
		// execution id would make the number of series unbounded.
		_meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
		_queryCount = _meter.CreateCounter<long>("step.servicenow_ticket_dedup.query.runs");
		_queryFailureCount = _meter.CreateCounter<long>("step.servicenow_ticket_dedup.query.failures");
		_activeQuery = _meter.CreateUpDownCounter<long>("step.servicenow_ticket_dedup.query.active");
		_resolveCount = _meter.CreateCounter<long>("step.servicenow_ticket_dedup.resolve.runs");
		_resolveFailureCount = _meter.CreateCounter<long>("step.servicenow_ticket_dedup.resolve.failures");
		_activeResolve = _meter.CreateUpDownCounter<long>("step.servicenow_ticket_dedup.resolve.active");
	}

	/// <inheritdoc/>
	protected override string IdField => "number";

	/// <inheritdoc/>
	protected override string RecordIdField => "sys_id";

	/// <inheritdoc/>
	protected override string DefaultOrderField => "sys_created_on";

	/// <inheritdoc/>
	protected override async Task<IReadOnlyList<IReadOnlyDictionary<string, string?>>> QueryTicketsAsync(TicketQuery query, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(query);

		// Names that reach the URL or the query are checked before anything is sent, and are not counted as ServiceNow failures.
		string table = ServiceNowTicketQueryBuilder.RequireTableName(query.TicketType);
		string encodedQuery = ServiceNowTicketQueryBuilder.Build(query.AssignmentGroup, query.Filter, query.OrderBy ?? DefaultOrderField, query.OrderDescending);
		List<string> fields = [.. query.Fields.Select(field => ServiceNowTicketQueryBuilder.RequireFieldName(field, nameof(query)))];
		if (query.Limit < 1)
		{
			throw new ArgumentException("The limit must be at least 1.", nameof(query));
		}

		ServiceNowParms parameters = new()
		{
			Fields = fields,
			ExcludeReferenceLink = true,
			DisplayValuePreference = query.UseDisplayValues ? ServiceNowEnums.DisplayValuePreference.True : ServiceNowEnums.DisplayValuePreference.False,
		};

		_activeQuery.Add(1);
		_queryCount.Add(1);
		int offset = 0;
		int pages = 0;
		bool reported = false;
		try
		{
			List<IReadOnlyDictionary<string, string?>> rows = new(Math.Min(query.Limit, PAGE_SIZE));
			while (rows.Count < query.Limit)
			{
				cancellationToken.ThrowIfCancellationRequested();

				int pageLimit = Math.Min(PAGE_SIZE, query.Limit - rows.Count);
				using ApiResponse<ServiceNowTableQueryResult> response = await _client.GetRecordsAsync(table, encodedQuery, pageLimit, offset, noCount: true, query: parameters, apiVersion: API_VERSION, cancellationToken: cancellationToken).ConfigureAwait(false);
				pages++;
				if (!response.IsSuccessStatusCode || response.Content is null)
				{
					// An answer produced by a cancelled call (a half-read body, the last failure the retry layer saw) is not a ServiceNow failure.
					cancellationToken.ThrowIfCancellationRequested();
				}

				if (!response.IsSuccessStatusCode)
				{
					ThrowIfNoAnswer(response);
					reported = true;
					if (_logger is not null)
					{
						ServiceNowTicketDedupStepLog.QueryRejected(_logger, table, StatusCodeOf(response), offset);
					}

					throw new InvalidOperationException($"ServiceNow answered the ticket query on table '{table}' with {DescribeStatus(response)}.");
				}

				if (response.Content is null)
				{
					throw new InvalidOperationException($"The ServiceNow answer to the ticket query on table '{table}' could not be read.");
				}

				int received = 0;
				foreach (Dictionary<string, object> row in response.Content.Result)
				{
					rows.Add(ToStrings(row));
					received++;
				}

				offset += received;
				if (received < pageLimit)
				{
					break;
				}
			}

			if (_logger is not null)
			{
				ServiceNowTicketDedupStepLog.QueryFinished(_logger, table, rows.Count, pages);
			}

			return rows;
		}
		catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
		{
			// Not a cancellation of the step: the HttpClient timeout (which bounds the whole HTTP retry sequence, Retry-After waits included)
			// cancelled the call. The step's own token is a different one, so this is a failure, and a transient one: the TimeoutException is what the
			// engine classifies as such, and the workflow retries the find. The message names the table only, never the URL or the query.
			_queryFailureCount.Add(1);
			if (_logger is not null)
			{
				ServiceNowTicketDedupStepLog.QueryException(_logger, exception, table, offset);
			}

			string message = $"The ServiceNow ticket query on table '{table}' timed out.";
			throw new StepFailureException(message, new TimeoutException(message, exception));
		}
		catch (Exception exception) when (exception is not OperationCanceledException && cancellationToken.IsCancellationRequested)
		{
			// A cancelled step (shutdown, lease loss, attempt timeout) makes Refit hand back an answer without a body and the HTTP
			// retry layer hand back the last failure. Report the cancellation itself: the failure it produced would be read as a
			// caller or configuration error, which the workflow does not retry.
			throw new OperationCanceledException("The ticket query was cancelled.", exception, cancellationToken);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			_queryFailureCount.Add(1);
			if (!reported && _logger is not null)
			{
				ServiceNowTicketDedupStepLog.QueryException(_logger, exception, table, offset);
			}

			throw new StepFailureException(exception.Message, exception);
		}
		finally
		{
			_activeQuery.Add(-1);
		}
	}

	/// <inheritdoc/>
	protected override async Task<TicketResolveStatus> ResolveTicketAsync(string ticketType, TicketDuplicateResolveItemV1 item, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(item);
		ArgumentNullException.ThrowIfNull(fields);

		string table = ServiceNowTicketQueryBuilder.RequireTableName(ticketType);
		string sysId = item.Duplicate.RecordId;
		if (!ServiceNowTicketQueryBuilder.IsSysId(sysId))
		{
			throw new ArgumentException("The record id of the duplicate is not a ServiceNow sys_id.", nameof(item));
		}

		// A copy typed for the client: the body is serialized after this method has handed it over.
		Dictionary<string, object> body = new(fields.Count, StringComparer.Ordinal);
		foreach ((string name, string value) in fields)
		{
			body[ServiceNowTicketQueryBuilder.RequireFieldName(name, nameof(fields))] = value;
		}

		ServiceNowParms parameters = new()
		{
			Fields = _updateResponseFields,
			ExcludeReferenceLink = true,
		};

		_activeResolve.Add(1);
		_resolveCount.Add(1);
		bool reported = false;
		try
		{
			using ApiResponse<ServiceNowTableRecordResult> response = await _client.UpdateRecordAsync(table, sysId, body, parameters, API_VERSION, cancellationToken).ConfigureAwait(false);
			if (response.IsSuccessStatusCode)
			{
				// The update is applied once the status says so; a body that cannot be read must not turn it into a failure.
				if (response.Error is not null && _logger is not null)
				{
					ServiceNowTicketDedupStepLog.ResolveResponseUnreadable(_logger, table);
				}

				return TicketResolveStatus.Resolved;
			}

			// An answer produced by a cancelled call (the last failure the retry layer saw) is not a ServiceNow rejection.
			cancellationToken.ThrowIfCancellationRequested();
			ThrowIfNoAnswer(response);
			if (response.StatusCode == HttpStatusCode.NotFound)
			{
				return TicketResolveStatus.NotFound;
			}

			reported = true;
			_resolveFailureCount.Add(1);
			if (_logger is not null)
			{
				ServiceNowTicketDedupStepLog.ResolveRejected(_logger, table, StatusCodeOf(response));
			}

			throw new InvalidOperationException($"ServiceNow answered the ticket update on table '{table}' with {DescribeStatus(response)}.");
		}
		catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
		{
			// See QueryTicketsAsync: the HttpClient timeout, not a cancellation of the step. The base class records this ticket as failed and goes on with
			// the next one. The update may have been applied before the timeout, which the message says; the step is idempotent, so a repeat is harmless.
			if (!reported)
			{
				_resolveFailureCount.Add(1);
				if (_logger is not null)
				{
					ServiceNowTicketDedupStepLog.ResolveException(_logger, exception, table);
				}
			}

			throw new TimeoutException($"The ServiceNow ticket update on table '{table}' timed out; it may have been applied.", exception);
		}
		catch (Exception exception) when (exception is not OperationCanceledException && cancellationToken.IsCancellationRequested)
		{
			// See QueryTicketsAsync: a cancelled step reports the cancellation, not the failure it caused.
			throw new OperationCanceledException("The ticket update was cancelled.", exception, cancellationToken);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			if (!reported)
			{
				_resolveFailureCount.Add(1);
				if (_logger is not null)
				{
					ServiceNowTicketDedupStepLog.ResolveException(_logger, exception, table);
				}
			}

			throw;
		}
		finally
		{
			_activeResolve.Add(-1);
		}
	}

	/// <summary>
	/// Rethrows the transport failure behind a response that has no status. Refit returns such a failure (a refused connection, a timeout) as a
	/// response that carries the exception, instead of throwing it. A timeout of the <see cref="HttpClient"/> comes back as a <see cref="TaskCanceledException"/>
	/// whose token is not the step's; the callers turn it into a failure when the step's own token is not cancelled.
	/// </summary>
	private static void ThrowIfNoAnswer(IApiResponse response)
	{
		if (response.StatusCode is null && response.Error?.InnerException is { } failure)
		{
			ExceptionDispatchInfo.Capture(failure).Throw();
		}
	}

	private static int StatusCodeOf(IApiResponse response) => response.StatusCode is { } status ? (int)status : 0;

	private static string DescribeStatus(IApiResponse response) => response.StatusCode is { } status ? $"HTTP {(int)status} ({status})" : "no HTTP status";

	/// <summary>
	/// Reads the values of a row as strings. The Table API returns every value as a JSON string (or null); anything else, for example the link
	/// object of a reference field when links were not excluded, is kept as its raw JSON text.
	/// </summary>
	private static Dictionary<string, string?> ToStrings(Dictionary<string, object> row)
	{
		Dictionary<string, string?> values = new(row.Count, StringComparer.Ordinal);
		foreach ((string name, object? value) in row)
		{
			values[name] = value switch
			{
				null => null,
				string text => text,
				JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
				JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
				JsonElement element => element.GetRawText(),
				_ => Convert.ToString(value, CultureInfo.InvariantCulture),
			};
		}

		return values;
	}
}
