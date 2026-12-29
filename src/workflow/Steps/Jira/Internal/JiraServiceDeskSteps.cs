// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Runs the steps of <see cref="IJiraServiceDeskSteps"/>; this part creates and reads requests.</summary>
/// <param name="client">Sends the requests.</param>
/// <param name="identities">Says who a connection is, for the search of an idempotency key.</param>
/// <param name="recent">Knows the issues that this process created, for that search.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class JiraServiceDeskSteps(
	JiraClient client, JiraIdentities identities, JiraRecentIssues recent, IMeterFactory? meterFactory)
	: JiraStepsBase(client, identities, recent, meterFactory), IJiraServiceDeskSteps
{
	private const string CREATE_REQUEST_STEP = "JiraServiceDesk/CreateRequest";

	private const string GET_REQUEST_STEP = "JiraServiceDesk/GetRequest";

	private const string REQUEST_PATH = "rest/servicedeskapi/request";

	// The ids of the fields of a request that the steps write and read
	private const string SUMMARY_FIELD = "summary";

	private const string DESCRIPTION_FIELD = "description";

	private const string LABELS_FIELD = "labels";

	/// <inheritdoc />
	public Task<JiraServiceDeskCreateRequestResultV1> CreateRequestV1Async(
		JiraServiceDeskCreateRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(CREATE_REQUEST_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_service_desk_create_request", () => CreateAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<JiraServiceDeskGetRequestResultV1> GetRequestV1Async(
		JiraServiceDeskGetRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(GET_REQUEST_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_service_desk_get_request", () => GetAsync(request, call, cancellationToken), cancellationToken);
	}

	private static string RequestPath(string issueKey) => REQUEST_PATH + "/" + JiraPaths.Segment(issueKey);

	// The address for an agent as Jira says it, which it does also when the connection goes through the gateway
	private static string? Address<T>(JiraReply<T> reply, JiraRequestReply request, string issueKey)
		=> reply.Text(request.Links?.Agent, JiraLimits.MAX_TOKEN_LENGTH) ?? reply.BrowseUrl(issueKey);

	private static JsonElement Field(JiraRequestReply request, string fieldId)
		=> request.RequestFieldValues?.FirstOrDefault(field => string.Equals(field?.FieldId, fieldId, StringComparison.Ordinal))?.Value ?? default;

	private static string? PlainString(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private async Task<JiraServiceDeskCreateRequestResultV1> CreateAsync(
		JiraServiceDeskCreateRequestRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.ServiceDeskId);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.RequestTypeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Summary);

		IReadOnlyList<string>? labels = null;
		if (request.IdempotencyKey is { } key)
		{
			// With the service desk in front of it, a blank key would still make a label
			ArgumentException.ThrowIfNullOrWhiteSpace(key, nameof(request));

			// The query cannot ask for the service desk, so the label names it with the key
			string marker = JiraMarker.Label($"{request.ServiceDeskId}/{key}");
			if (await FindRequestAsync(marker, call, cancellationToken).ConfigureAwait(false) is { } found)
			{
				return found;
			}

			await RequireLabelsAsync(request, call, cancellationToken).ConfigureAwait(false);
			labels = [marker];
		}

		// An empty description is none
		JiraNode? description = string.IsNullOrEmpty(request.Description) ? null : JiraDocument.FromPlainText(request.Description);
		JiraNewRequest body = new(
			request.ServiceDeskId, request.RequestTypeId, new JiraRequestFields(request.Summary, description, labels),
			description is null ? null : true);
		JiraReply<JiraRequestReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, REQUEST_PATH, body, JiraJsonContext.Default.JiraNewRequest, JiraJsonContext.Default.JiraRequestReply,
			cancellationToken).ConfigureAwait(false);
		JiraRequestReply created = reply.Body ?? throw JiraClient.NoResult(call);
		string issueKey = Required(reply.Text(created.IssueKey), call);
		if (labels is not null)
		{
			Recent.Add(call.Connection, created.IssueId);
		}

		return new JiraServiceDeskCreateRequestResultV1(
			issueKey, Address(reply, created, issueKey), reply.Text(created.CurrentStatus?.Status), AlreadyExisted: false);
	}

	// The request that the account of the connection created with the label of a key, or null
	private async Task<JiraServiceDeskCreateRequestResultV1?> FindRequestAsync(string marker, JiraCall call, CancellationToken cancellationToken)
	{
		JiraReply<JiraIssueReply?> found =
			await FindMarkedAsync(string.Empty, marker, "labels,creator", call, cancellationToken).ConfigureAwait(false);
		if (found.Body is null)
		{
			return null;
		}

		// The search knows the issue; its request has the status that the customer is shown
		JiraReply<JiraRequestReply> reply = await Client.GetAsync(
			call, RequestPath(Required(found.Text(found.Body.Key), call)), JiraJsonContext.Default.JiraRequestReply, cancellationToken)
			.ConfigureAwait(false);
		string issueKey = Required(reply.Text(reply.Body.IssueKey), call);
		return new JiraServiceDeskCreateRequestResultV1(
			issueKey, Address(reply, reply.Body, issueKey), reply.Text(reply.Body.CurrentStatus?.Status), AlreadyExisted: true);
	}

	// Jira can put a label on a new request only when its request type has the field; without it, a repeat would create a second request
	private async Task RequireLabelsAsync(JiraServiceDeskCreateRequestRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		string path = $"rest/servicedeskapi/servicedesk/{JiraPaths.Segment(request.ServiceDeskId)}"
			+ $"/requesttype/{JiraPaths.Segment(request.RequestTypeId)}/field";
		JiraReply<JiraRequestTypeFields> reply = await Client
			.GetAsync(call, path, JiraJsonContext.Default.JiraRequestTypeFields, cancellationToken)
			.ConfigureAwait(false);
		if (!(reply.Body.RequestTypeFields ?? throw JiraClient.NoResult(call))
			.Any(static field => string.Equals(field?.FieldId, LABELS_FIELD, StringComparison.Ordinal)))
		{
			throw new StepFailureException(
				$"{call.Step} through the connection '{call.Connection}' needs the field Labels on the request type "
					+ $"'{JiraText.Cut(request.RequestTypeId, JiraLimits.MAX_TEXT_LENGTH)}' for an idempotency key. "
					+ "Add the field to the request type, or leave the key out.",
				(FailureDetails?)null);
		}
	}

	private async Task<JiraServiceDeskGetRequestResultV1> GetAsync(
		JiraServiceDeskGetRequestRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		JiraReply<JiraRequestReply> reply = await Client
			.GetAsync(call, RequestPath(request.IssueKey), JiraJsonContext.Default.JiraRequestReply, cancellationToken)
			.ConfigureAwait(false);
		string issueKey = Required(reply.Text(reply.Body.IssueKey), call);

		// A description is a string of markup, or a document
		JsonElement description = Field(reply.Body, DESCRIPTION_FIELD);

		return new JiraServiceDeskGetRequestResultV1(
			issueKey,
			Address(reply, reply.Body, issueKey),
			reply.Text(reply.Body.Summary ?? PlainString(Field(reply.Body, SUMMARY_FIELD))),
			reply.Text(PlainString(description) ?? JiraDocument.ToPlainText(description), JiraLimits.MAX_BODY_LENGTH),
			reply.Text(reply.Body.CurrentStatus?.Status),
			reply.Text(reply.Body.RequestTypeId));
	}
}
