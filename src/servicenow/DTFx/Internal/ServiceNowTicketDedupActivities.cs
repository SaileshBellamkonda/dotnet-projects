// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.ExceptionServices;

namespace GoldBull.ServiceNow.DTFx.Internal;

/// <summary>
/// Implements the ticket-dedup activities for ServiceNow: it reads the tickets of an assignment group through the Table API and closes a
/// duplicate by updating its record.
/// </summary>
/// <remarks>
/// <para>
/// Everything that is not ServiceNow specific (validation, the field set to fetch, the derived fields, the matching, the projection of the
/// result) is inherited from <see cref="TicketDedupActivitiesBase"/>. This class supplies only the three field names and the two Table API
/// calls.
/// </para>
/// <para>
/// A query reads one page of at most <see cref="PAGE_SIZE"/> rows at a time by offset, with <c>sysparm_no_count=true</c>, and stops at the
/// requested limit or at the first short page. It does not use <c>IServiceNowTableApiClient.QueryAsync</c>, which replaces any caller ordering
/// and pages by the <c>X-Total-Count</c> header. Every value is read as a string: reference fields come back as the referenced record's
/// display value or <c>sys_id</c> (<c>exclude_reference_link=true</c>), never as a link object.
/// </para>
/// <para>
/// The calls use the client's <c>GetRecordsAsync</c> and <c>UpdateRecordAsync</c> methods, whose result types (<c>ServiceNowTableQueryResult</c>
/// and <c>ServiceNowTableRecordResult</c>) read the <c>{"result": ...}</c> envelope themselves, so the response transformer of
/// <c>ServiceNow.Api.Client</c> deliberately leaves those two methods alone. The generic <c>GetAsync&lt;T&gt;</c> and
/// <c>UpdateAsync&lt;TReq, TResp&gt;</c> methods get the envelope removed by that transformer and would work as well; the legacy methods are kept
/// here so that this feature does not depend on how the transformer recognizes a method.
/// </para>
/// <para>
/// A failed read is thrown as a <c>DurableTaskFailureException</c> so the activity fails and the orchestration reports the find as failed. Its inner
/// exception tells the orchestration's retry policy whether to try again. A response with a non-success status is an <see cref="InvalidOperationException"/>, which the
/// orchestration does not retry: the HTTP layer already retried a status that may pass (408, 429 and 5xx) four times, and a second layer of retries on top would
/// multiply the attempts against a server that is struggling. An <see cref="HttpClient"/> timeout, which also bounds the HTTP retry sequence, is a <see cref="TimeoutException"/>
/// that is retried, and so is a failure of the transport (a refused connection, say). A failed update is thrown as an <see cref="InvalidOperationException"/>
/// (or, for a timeout, a <see cref="TimeoutException"/> that says the update may have been applied) that the base class turns into that ticket's <c>Failed</c> outcome.
/// No exception message or log line carries a response body.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every ServiceNow failure of a read must be counted, logged once and surfaced as a DurableTaskFailureException so the orchestration can map it to a failed find; the update path rethrows to the base class, which records it as that ticket's outcome.")]
internal sealed class ServiceNowTicketDedupActivities : TicketDedupActivitiesBase
{
	/// <summary>The number of rows read per Table API request.</summary>
	internal const int PAGE_SIZE = 200;

	/// <summary>The Table API version the requests use.</summary>
	internal const string API_VERSION = "v2";

	private static readonly string[] _updateResponseFields = ["sys_id", "number"];

	private readonly IServiceNowTableApiClient _client;

	private readonly ILogger<ServiceNowTicketDedupActivities>? _logger;

	private readonly Meter _meter;

	private readonly Counter<long> _queryCount;

	private readonly Counter<long> _queryFailureCount;

	private readonly UpDownCounter<long> _activeQuery;

	private readonly Counter<long> _resolveCount;

	private readonly Counter<long> _resolveFailureCount;

	private readonly UpDownCounter<long> _activeResolve;

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowTicketDedupActivities"/> class.
	/// </summary>
	/// <param name="client">The ServiceNow Table API client.</param>
	/// <param name="ruleEngine">The JsonLogic engine that parses and applies the comparison rules.</param>
	/// <param name="logger">The logger, or <see langword="null"/> to log nothing.</param>
	/// <param name="meterFactory">The meter factory, or <see langword="null"/> to use the shared DTFx meter.</param>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> or <paramref name="ruleEngine"/> is <see langword="null"/>.</exception>
	public ServiceNowTicketDedupActivities(
		IServiceNowTableApiClient client,
		IJsonLogicEngine ruleEngine,
		ILogger<ServiceNowTicketDedupActivities>? logger,
		IMeterFactory? meterFactory)
		: base(ruleEngine)
	{
		ArgumentNullException.ThrowIfNull(client);

		_client = client;
		_logger = logger;

		// The meter factory is optional; without one the shared instance is used. The instruments carry no tags: a ticket, a group or an
		// execution id would make the number of series unbounded.
		_meter = meterFactory?.Create(DTFxMeter.Instance.Name, "V1") ?? DTFxMeter.Instance;
		_queryCount = _meter.CreateCounter<long>("activity.servicenow_ticket_dedup.query.runs");
		_queryFailureCount = _meter.CreateCounter<long>("activity.servicenow_ticket_dedup.query.failures");
		_activeQuery = _meter.CreateUpDownCounter<long>("activity.servicenow_ticket_dedup.query.active");
		_resolveCount = _meter.CreateCounter<long>("activity.servicenow_ticket_dedup.resolve.runs");
		_resolveFailureCount = _meter.CreateCounter<long>("activity.servicenow_ticket_dedup.resolve.failures");
		_activeResolve = _meter.CreateUpDownCounter<long>("activity.servicenow_ticket_dedup.resolve.active");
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
				if (!response.IsSuccessStatusCode)
				{
					ThrowIfNoAnswer(response);
					reported = true;
					if (_logger is not null)
					{
						ServiceNowTicketDedupActivityLog.QueryRejected(_logger, table, StatusCodeOf(response), offset);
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
				ServiceNowTicketDedupActivityLog.QueryFinished(_logger, table, rows.Count, pages);
			}

			return rows;
		}
		catch (OperationCanceledException exception)
		{
			// The activity runs without a cancellation token (the framework hands it none), so every cancellation here is the HttpClient timeout, which also bounds the
			// whole HTTP retry sequence, Retry-After waits included. It is a failure, and a transient one: the TimeoutException is what the orchestration's retry policy retries.
			// The message names the table only, never the URL or the query.
			_queryFailureCount.Add(1);
			if (_logger is not null)
			{
				ServiceNowTicketDedupActivityLog.QueryException(_logger, exception, table, offset);
			}

			string message = $"The ServiceNow ticket query on table '{table}' timed out.";
			throw new DurableTaskFailureException(message, new TimeoutException(message, exception));
		}
		catch (Exception exception)
		{
			_queryFailureCount.Add(1);
			if (!reported && _logger is not null)
			{
				ServiceNowTicketDedupActivityLog.QueryException(_logger, exception, table, offset);
			}

			throw new DurableTaskFailureException(exception.Message, exception);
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
					ServiceNowTicketDedupActivityLog.ResolveResponseUnreadable(_logger, table);
				}

				return TicketResolveStatus.Resolved;
			}

			ThrowIfNoAnswer(response);
			if (response.StatusCode == HttpStatusCode.NotFound)
			{
				return TicketResolveStatus.NotFound;
			}

			reported = true;
			_resolveFailureCount.Add(1);
			if (_logger is not null)
			{
				ServiceNowTicketDedupActivityLog.ResolveRejected(_logger, table, StatusCodeOf(response));
			}

			throw new InvalidOperationException($"ServiceNow answered the ticket update on table '{table}' with {DescribeStatus(response)}.");
		}
		catch (OperationCanceledException exception)
		{
			// See QueryTicketsAsync: the HttpClient timeout, not a cancellation. The base class records this ticket as failed and goes on with the next one. The update may
			// have been applied before the timeout, which the message says; resolving sets fixed values, so a repeat is harmless.
			if (!reported)
			{
				_resolveFailureCount.Add(1);
				if (_logger is not null)
				{
					ServiceNowTicketDedupActivityLog.ResolveException(_logger, exception, table);
				}
			}

			throw new TimeoutException($"The ServiceNow ticket update on table '{table}' timed out; it may have been applied.", exception);
		}
		catch (Exception exception)
		{
			if (!reported)
			{
				_resolveFailureCount.Add(1);
				if (_logger is not null)
				{
					ServiceNowTicketDedupActivityLog.ResolveException(_logger, exception, table);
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
	/// response that carries the exception, instead of throwing it.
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
