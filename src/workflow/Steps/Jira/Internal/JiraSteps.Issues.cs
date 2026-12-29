// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>The issue and search steps.</summary>
internal sealed partial class JiraSteps
{
	private const string CREATE_ISSUE_STEP = "Jira/CreateIssue";

	private const string GET_ISSUE_STEP = "Jira/GetIssue";

	private const string UPDATE_ISSUE_STEP = "Jira/UpdateIssue";

	private const string SEARCH_ISSUES_STEP = "Jira/SearchIssues";

	private const string SEARCH_PATH = "rest/api/3/search/jql?jql=";

	// The most issues with the label of one key that are looked at
	private const int MARKED_ISSUES = 50;

	/// <inheritdoc />
	public Task<JiraCreateIssueResultV1> CreateIssueV1Async(
		JiraCreateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(CREATE_ISSUE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_create_issue", () => CreateAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<JiraGetIssueResultV1> GetIssueV1Async(
		JiraGetIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(GET_ISSUE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_get_issue", () => ReadAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<JiraUpdateIssueResultV1> UpdateIssueV1Async(
		JiraUpdateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(UPDATE_ISSUE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_update_issue", () => UpdateAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<JiraSearchIssuesResultV1> SearchIssuesV1Async(
		JiraSearchIssuesRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(SEARCH_ISSUES_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_search_issues", () => SearchAsync(request, call, cancellationToken), cancellationToken);
	}

	// A text of workflow input inside a JQL string, which it cannot end
	private static string Quoted(string value)
		=> $"\"{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

	private static string Required(string? value, JiraCall call) => string.IsNullOrEmpty(value) ? throw JiraClient.NoResult(call) : value;

	private async Task<JiraCreateIssueResultV1> CreateAsync(
		JiraCreateIssueRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Project);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.IssueType);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Summary);
		IReadOnlyList<string>? labels = request.Labels is null ? null : JiraMarker.Checked(request.Labels);

		if (request.IdempotencyKey is { } key)
		{
			string marker = JiraMarker.Label(key);
			if (await FindAsync(request.Project, marker, call, cancellationToken).ConfigureAwait(false) is { } found)
			{
				return found;
			}

			labels = [.. labels ?? [], marker];
		}

		JiraIssueInput fields = new()
		{
			Project = new JiraKeyed(request.Project),
			IssueType = new JiraNamed(request.IssueType),
			Summary = request.Summary,
			Description = request.Description is null ? null : JiraDocument.FromPlainText(request.Description),
			Labels = labels,
		};
		JiraReply<JiraIssueReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, "rest/api/3/issue", new JiraIssueWrite(fields), JiraJsonContext.Default.JiraIssueWrite,
			JiraJsonContext.Default.JiraIssueReply, cancellationToken).ConfigureAwait(false);
		string issueKey = Required(reply.Text(reply.Body?.Key), call);
		if (request.IdempotencyKey is not null)
		{
			Recent.Add(call.Connection, reply.Body?.Id);
		}

		return new JiraCreateIssueResultV1(issueKey, reply.BrowseUrl(issueKey), Status: null, AlreadyExisted: false);
	}

	// The issue of the project that the account of the connection created with the label of a key, or null
	private async Task<JiraCreateIssueResultV1?> FindAsync(string project, string marker, JiraCall call, CancellationToken cancellationToken)
	{
		string account = await Identities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);
		string jql = $"project = {Quoted(project)} AND labels = {Quoted(marker)} AND creator = currentUser() ORDER BY created ASC";
		StringBuilder path = new(SEARCH_PATH + Uri.EscapeDataString(jql));
		_ = path.Append(CultureInfo.InvariantCulture, $"&maxResults={MARKED_ISSUES}&fields=summary,status,labels,creator");
		foreach (long id in Recent.Get(call.Connection))
		{
			_ = path.Append(CultureInfo.InvariantCulture, $"&reconcileIssues={id}");
		}

		JiraReply<JiraSearchReply> reply = await Client
			.GetAsync(call, path.ToString(), JiraJsonContext.Default.JiraSearchReply, cancellationToken)
			.ConfigureAwait(false);

		// The query is checked against what each issue says, since only an own issue may stand for the one to create
		JiraIssueReply? found = (reply.Body.Issues ?? throw JiraClient.NoResult(call)).FirstOrDefault(issue
			=> string.Equals(issue.Fields?.Creator?.AccountId, account, StringComparison.Ordinal)
				&& issue.Fields?.Labels?.Contains(marker, StringComparer.Ordinal) == true);
		if (found is null)
		{
			return null;
		}

		string issueKey = Required(reply.Text(found.Key), call);
		return new JiraCreateIssueResultV1(issueKey, reply.BrowseUrl(issueKey), reply.Text(found.Fields?.Status?.Name), AlreadyExisted: true);
	}

	private async Task<JiraGetIssueResultV1> ReadAsync(JiraGetIssueRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		JiraReply<JiraIssueReply> reply = await Client.GetAsync(
			call, IssuePath(request.IssueKey) + "?fields=summary,description,issuetype,status,labels", JiraJsonContext.Default.JiraIssueReply,
			cancellationToken).ConfigureAwait(false);
		string issueKey = Required(reply.Text(reply.Body.Key), call);
		JiraIssueFieldsReply fields = reply.Body.Fields ?? throw JiraClient.NoResult(call);

		return new JiraGetIssueResultV1(
			issueKey,
			reply.BrowseUrl(issueKey),
			reply.Text(fields.Summary) ?? string.Empty,
			reply.Text(JiraDocument.ToPlainText(fields.Description), JiraLimits.MAX_BODY_LENGTH),
			reply.Text(fields.IssueType?.Name),
			reply.Text(fields.Status?.Name),
			[.. (fields.Labels ?? []).Where(static label => !JiraMarker.IsMarker(label)).Take(JiraLimits.MAX_ITEMS)
				.Select(label => reply.Text(label)).OfType<string>()]);
	}

	private async Task<JiraUpdateIssueResultV1> UpdateAsync(
		JiraUpdateIssueRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		if (request.Summary is not null)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(request.Summary);
		}

		IReadOnlyList<string>? labels = request.Labels is null ? null : JiraMarker.Checked(request.Labels);
		string path = IssuePath(request.IssueKey);

		// New labels replace all there are, so the label of an idempotency key is read and written again
		if (labels is not null)
		{
			JiraReply<JiraIssueReply> current = await Client
				.GetAsync(call, path + "?fields=labels", JiraJsonContext.Default.JiraIssueReply, cancellationToken)
				.ConfigureAwait(false);
			JiraIssueFieldsReply fields = current.Body.Fields ?? throw JiraClient.NoResult(call);
			labels = [.. labels, .. (fields.Labels ?? []).Where(JiraMarker.IsMarker).OfType<string>()];
		}

		JiraIssueInput change = new()
		{
			Summary = request.Summary,
			Description = request.Description is null ? null : JiraDocument.FromPlainText(request.Description),
			Labels = labels,
		};
		JiraReply<JiraIssueReply?> reply = await Client.SendAsync(
			call, HttpMethod.Put, path + "?returnIssue=true", new JiraIssueWrite(change), JiraJsonContext.Default.JiraIssueWrite,
			JiraJsonContext.Default.JiraIssueReply, cancellationToken).ConfigureAwait(false);

		// The change is made, also when the answer does not hold the issue
		string issueKey = reply.Text(reply.Body?.Key) ?? request.IssueKey;
		return new JiraUpdateIssueResultV1(issueKey, reply.BrowseUrl(issueKey));
	}

	private async Task<JiraSearchIssuesResultV1> SearchAsync(
		JiraSearchIssuesRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Jql);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.MaxResults);

		int most = Math.Min(request.MaxResults, JiraLimits.MAX_ITEMS);
		string path = string.Create(
			CultureInfo.InvariantCulture, $"{SEARCH_PATH}{Uri.EscapeDataString(request.Jql)}&maxResults={most}&fields=summary,status");
		if (request.NextPageToken is { Length: > 0 } token)
		{
			path += "&nextPageToken=" + Uri.EscapeDataString(token);
		}

		JiraReply<JiraSearchReply> reply = await Client
			.GetAsync(call, path, JiraJsonContext.Default.JiraSearchReply, cancellationToken)
			.ConfigureAwait(false);
		List<JiraIssueReply> issues = reply.Body.Issues ?? throw JiraClient.NoResult(call);

		// A token that was cut would ask for another page, so one past the limit is no result
		string? next = reply.Body.IsLast || string.IsNullOrEmpty(reply.Body.NextPageToken) ? null : reply.Redaction.Redact(reply.Body.NextPageToken);
		if (next?.Length > JiraLimits.MAX_TOKEN_LENGTH)
		{
			throw JiraClient.NoResult(call);
		}

		return new JiraSearchIssuesResultV1([.. issues.Take(most).Select(Summarize)], next);

		JiraIssueSummaryV1 Summarize(JiraIssueReply issue)
		{
			string issueKey = Required(reply.Text(issue.Key), call);
			return new JiraIssueSummaryV1(
				issueKey, reply.BrowseUrl(issueKey), reply.Text(issue.Fields?.Summary) ?? string.Empty, reply.Text(issue.Fields?.Status?.Name));
		}
	}
}
