// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>What the Jira and the Jira Service Management steps share: a request of a service desk is an issue of the platform too.</summary>
/// <param name="client">Sends the requests.</param>
/// <param name="identities">Says who a connection is, for the search of an idempotency key.</param>
/// <param name="recent">Knows the issues that this process created, for that search.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal abstract class JiraStepsBase(JiraClient client, JiraIdentities identities, JiraRecentIssues recent, IMeterFactory? meterFactory)
{
	private const string SEARCH_PATH = "rest/api/3/search/jql?jql=";

	// The most issues with the label of one key that are looked at
	private const int MARKED_ISSUES = 50;

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	internal JiraClient Client { get; } = client;

	internal JiraIdentities Identities { get; } = identities;

	internal JiraRecentIssues Recent { get; } = recent;

	/// <summary>Writes the path of an issue, with its key or id as one segment.</summary>
	protected static string IssuePath(string issueKey) => "rest/api/3/issue/" + JiraPaths.Segment(issueKey);

	/// <summary>Writes a text of workflow input as a JQL string, which it cannot end.</summary>
	protected static string Quoted(string value)
		=> $"\"{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

	/// <summary>Gets a value that an answer has to hold.</summary>
	protected static string Required(string? value, JiraCall call) => string.IsNullOrEmpty(value) ? throw JiraClient.NoResult(call) : value;

	/// <summary>Picks the transition with this id, or else the only one with this name.</summary>
	protected static JiraTransitionReply Picked(
		IReadOnlyList<JiraTransitionReply> transitions, string named, JiraCall call, IConnectionRedaction redaction)
	{
		if (transitions.FirstOrDefault(transition => string.Equals(transition.Id, named, StringComparison.Ordinal)) is { } byId)
		{
			return byId;
		}

		List<JiraTransitionReply> byName = [.. transitions.Where(transition => string.Equals(transition.Name, named, StringComparison.OrdinalIgnoreCase))];
		if (byName.Count == 1)
		{
			return byName[0];
		}

		// The ids and names are text of Jira: redacted before they are cut
		string what = byName.Count == 0
			? $"found no transition '{JiraText.Cut(named, JiraLimits.MAX_TEXT_LENGTH)}' that the issue can make. It can make: "
				+ Listed(transitions.Select(static transition => $"{transition.Name} ({transition.Id})"))
			: $"found more than one transition '{JiraText.Cut(named, JiraLimits.MAX_TEXT_LENGTH)}'. Give the id: "
				+ Listed(byName.Select(static transition => transition.Id));
		throw new StepFailureException($"{call.Step} through the connection '{call.Connection}' {what}.", (FailureDetails?)null);

		string Listed(IEnumerable<string?> items)
			=> string.Join(", ", items) is { Length: > 0 } list ? JiraText.Cut(redaction.Redact(list), JiraLimits.MAX_TEXT_LENGTH) : "none";
	}

	/// <summary>
	/// Searches the issues with the label of a key that the account of the connection created, the oldest first, so that nobody else can plant one.
	/// </summary>
	/// <param name="filter">What else the query asks for, ending in <c>AND</c>, or an empty string.</param>
	/// <param name="marker">The label of the key.</param>
	/// <param name="fields">The fields to read, which hold <c>labels</c> and <c>creator</c>.</param>
	/// <param name="call">The call.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	protected async Task<JiraReply<JiraIssueReply?>> FindMarkedAsync(
		string filter, string marker, string fields, JiraCall call, CancellationToken cancellationToken)
	{
		string account = await Identities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);
		string jql = $"{filter}labels = {Quoted(marker)} AND creator = currentUser() ORDER BY created ASC";
		string path = string.Create(
			CultureInfo.InvariantCulture, $"{SEARCH_PATH}{Uri.EscapeDataString(jql)}&maxResults={MARKED_ISSUES}&fields={fields}");
		path += string.Concat(Recent.Get(call.Connection).Select(static id => string.Create(CultureInfo.InvariantCulture, $"&reconcileIssues={id}")));

		JiraReply<JiraSearchReply> reply = await Client
			.GetAsync(call, path, JiraJsonContext.Default.JiraSearchReply, cancellationToken)
			.ConfigureAwait(false);

		// The query is checked against what each issue says, since only an own issue may stand for the one to create
		JiraIssueReply? found = (reply.Body.Issues ?? throw JiraClient.NoResult(call)).FirstOrDefault(issue
			=> string.Equals(issue.Fields?.Creator?.AccountId, account, StringComparison.Ordinal)
				&& issue.Fields?.Labels?.Contains(marker, StringComparer.Ordinal) == true);
		return new JiraReply<JiraIssueReply?>(found, reply.Redaction, reply.BaseAddress);
	}

	/// <summary>
	/// Searches the newest comments of an issue for one that the account of the connection added with the property of a key.
	/// </summary>
	/// <returns>A <see cref="Task{TResult}"/> that returns the comment, with its id fit for a result, or <see langword="null"/>.</returns>
	protected async Task<JiraCommentReply?> FindCommentAsync(string issuePath, string marker, JiraCall call, CancellationToken cancellationToken)
	{
		string account = await Identities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);
		bool Own(JiraCommentReply comment) => string.Equals(comment.Author?.AccountId, account, StringComparison.Ordinal);

		JiraReply<JiraCommentPage> newest = await Client.GetAsync(
			call, string.Create(CultureInfo.InvariantCulture, $"{issuePath}/comment?orderBy=-created&maxResults={JiraLimits.MAX_ITEMS}"),
			JiraJsonContext.Default.JiraCommentPage, cancellationToken).ConfigureAwait(false);
		List<long> ids = [];
		foreach (JiraCommentReply comment in (newest.Body.Comments ?? throw JiraClient.NoResult(call)).Where(Own))
		{
			if (long.TryParse(comment.Id, NumberStyles.None, CultureInfo.InvariantCulture, out long id))
			{
				ids.Add(id);
			}
		}

		if (ids.Count == 0)
		{
			return null;
		}

		// Only this list gives the properties of the comments
		JiraReply<JiraCommentList?> listed = await Client.SendAsync(
			call, HttpMethod.Post, "rest/api/3/comment/list?expand=properties", new JiraCommentIds(ids), JiraJsonContext.Default.JiraCommentIds,
			JiraJsonContext.Default.JiraCommentList, cancellationToken).ConfigureAwait(false);
		JiraCommentReply? found = (listed.Body?.Values ?? throw JiraClient.NoResult(call)).FirstOrDefault(comment
			=> Own(comment) && comment.Properties?.Any(property => string.Equals(property.Key, marker, StringComparison.Ordinal)) == true);

		return found is null ? null : found with { Id = Required(listed.Text(found.Id), call) };
	}

	/// <summary>Runs a step with its counters, and turns what it throws into the failure of the step.</summary>
	protected async Task<TResult> RunAsync<TResult>(JiraCall call, string counter, Func<Task<TResult>> run, CancellationToken cancellationToken)
	{
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>(counter + ".active");
		_meter.CreateCounter<long>(counter + ".runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>(counter + ".failures").Add(1);
			if (exception is StepFailureException)
			{
				throw;
			}

			// These are written here or by the connection and quote nothing of the service; of any other only the type goes on.
			throw exception is ConnectionException or ArgumentException or InvalidOperationException
				? new StepFailureException(exception.Message, exception)
				: new StepFailureException($"{call.Step} failed with {exception.GetType().Name}.", (FailureDetails?)null);
		}
		finally
		{
			active.Add(-1);
		}
	}
}
