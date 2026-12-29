// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>The issue and comment steps.</summary>
internal sealed partial class GitHubSteps
{
	private const string CREATE_ISSUE_STEP = "GitHub/CreateIssue";

	private const string GET_ISSUE_STEP = "GitHub/GetIssue";

	private const string UPDATE_ISSUE_STEP = "GitHub/UpdateIssue";

	private const string ADD_COMMENT_STEP = "GitHub/AddComment";

	private const string OPEN = "open";

	private const string CLOSED = "closed";

	/// <inheritdoc />
	public Task<GitHubCreateIssueResultV1> CreateIssueV1Async(
		GitHubCreateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(CREATE_ISSUE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_create_issue", () => CreateAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitHubGetIssueResultV1> GetIssueV1Async(
		GitHubGetIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(GET_ISSUE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_get_issue", () => ReadAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitHubUpdateIssueResultV1> UpdateIssueV1Async(
		GitHubUpdateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(UPDATE_ISSUE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_update_issue", () => UpdateAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitHubAddCommentResultV1> AddCommentV1Async(
		GitHubAddCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(ADD_COMMENT_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_add_comment", () => CommentAsync(request, call, cancellationToken), cancellationToken);
	}

	private static string IssuePath(string owner, string repository, long number)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
		return string.Create(CultureInfo.InvariantCulture, $"{GitHubPaths.Repository(owner, repository)}/issues/{number}");
	}

	// The number, address and state that every result of an issue holds
	private static (long Number, string Url, string State) Named(GitHubReply<GitHubIssueReply> issue, GitHubCall call)
		=> issue.Body.Number > 0
			&& issue.Text(issue.Body.HtmlUrl, GitHubLimits.MAX_URL_LENGTH) is { } url
			&& issue.Text(issue.Body.State) is { } state
				? (issue.Body.Number, url, state)
				: throw GitHubClient.NoResult(call);

	private static GitHubCreateIssueResultV1 Created(GitHubReply<GitHubIssueReply> issue, GitHubCall call, bool alreadyExisted)
	{
		(long number, string url, string state) = Named(issue, call);
		return new GitHubCreateIssueResultV1(number, url, state, alreadyExisted);
	}

	private static GitHubAddCommentResultV1 Added(GitHubReply<GitHubCommentReply> comment, GitHubCall call, bool alreadyExisted)
		=> comment.Body.Id > 0 && comment.Text(comment.Body.HtmlUrl, GitHubLimits.MAX_URL_LENGTH) is { } url
			? new GitHubAddCommentResultV1(comment.Body.Id, url, alreadyExisted)
			: throw GitHubClient.NoResult(call);

	private async Task<GitHubCreateIssueResultV1> CreateAsync(
		GitHubCreateIssueRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Title);
		string issues = GitHubPaths.Repository(request.Owner, request.Repository) + "/issues";
		string? body = request.Body is null ? null : GitHubMarker.Break(request.Body);

		if (request.IdempotencyKey is { } key)
		{
			string comment = GitHubMarker.Comment(key);
			GitHubIdentity identity = await Identities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);
			string search = issues + "?state=all&sort=created&direction=desc"
				+ (identity.Creator is { } creator ? "&creator=" + Uri.EscapeDataString(creator) : string.Empty);

			bool Marked(GitHubIssueReply issue)
				=> issue.PullRequest.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
					&& issue.Body?.Contains(comment, StringComparison.Ordinal) == true
					&& identity.Owns(issue.User, issue.PerformedViaGithubApp);

			GitHubReply<IReadOnlyList<GitHubIssueReply>> recent = await Client.ListAsync(
				call, search, GitHubJsonContext.Default.ListGitHubIssueReply, GitHubLimits.MAX_ITEMS, Marked, cancellationToken).ConfigureAwait(false);
			if (recent.Body.FirstOrDefault(Marked) is { } found)
			{
				return Created(new GitHubReply<GitHubIssueReply>(found, recent.Redaction), call, alreadyExisted: true);
			}

			body = GitHubMarker.Under(body, comment);
		}

		GitHubReply<GitHubIssueReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, issues, new GitHubNewIssue(request.Title, body, request.Labels), GitHubJsonContext.Default.GitHubNewIssue,
			GitHubJsonContext.Default.GitHubIssueReply, cancellationToken).ConfigureAwait(false);
		return Created(
			new GitHubReply<GitHubIssueReply>(reply.Body ?? throw GitHubClient.NoResult(call), reply.Redaction), call, alreadyExisted: false);
	}

	private async Task<GitHubGetIssueResultV1> ReadAsync(GitHubGetIssueRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		GitHubReply<GitHubIssueReply> issue = await Client.GetAsync(
			call, IssuePath(request.Owner, request.Repository, request.Number), GitHubJsonContext.Default.GitHubIssueReply, cancellationToken)
			.ConfigureAwait(false);
		(long number, string url, string state) = Named(issue, call);

		return new GitHubGetIssueResultV1(
			number,
			url,
			state,
			issue.Text(issue.Body.Title, GitHubLimits.MAX_TITLE_LENGTH),
			issue.Text(issue.Body.Body, GitHubLimits.MAX_BODY_LENGTH),
			[.. (issue.Body.Labels ?? []).Take(GitHubLimits.MAX_LABELS).Select(label => issue.Text(label?.Name)).OfType<string>()]);
	}

	private async Task<GitHubUpdateIssueResultV1> UpdateAsync(
		GitHubUpdateIssueRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		if (request.State is not (null or OPEN or CLOSED))
		{
			throw new ArgumentException($"The state of an issue is '{OPEN}' or '{CLOSED}'.", nameof(request));
		}

		GitHubReply<GitHubIssueReply?> reply = await Client.SendAsync(
			call, HttpMethod.Patch, IssuePath(request.Owner, request.Repository, request.Number),
			new GitHubIssueChange(request.Title, request.State, request.Labels), GitHubJsonContext.Default.GitHubIssueChange,
			GitHubJsonContext.Default.GitHubIssueReply, cancellationToken).ConfigureAwait(false);
		(long number, string url, string state) = Named(
			new GitHubReply<GitHubIssueReply>(reply.Body ?? throw GitHubClient.NoResult(call), reply.Redaction), call);

		return new GitHubUpdateIssueResultV1(number, url, state);
	}

	private async Task<GitHubAddCommentResultV1> CommentAsync(
		GitHubAddCommentRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Body);
		string issue = IssuePath(request.Owner, request.Repository, request.Number);
		string body = GitHubMarker.Break(request.Body);

		if (request.IdempotencyKey is { } key)
		{
			string comment = GitHubMarker.Comment(key);
			if (await FindCommentAsync(issue, comment, call, cancellationToken).ConfigureAwait(false) is { } found)
			{
				return Added(found, call, alreadyExisted: true);
			}

			body = GitHubMarker.Under(body, comment);
		}

		GitHubReply<GitHubCommentReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, issue + "/comments", new GitHubNewComment(body), GitHubJsonContext.Default.GitHubNewComment,
			GitHubJsonContext.Default.GitHubCommentReply, cancellationToken).ConfigureAwait(false);
		return Added(
			new GitHubReply<GitHubCommentReply>(reply.Body ?? throw GitHubClient.NoResult(call), reply.Redaction), call, alreadyExisted: false);
	}

	// GitHub lists comments oldest first, so the search starts some pages before the last one. It goes on while pages are full, since the count that
	// the issue gives can lag behind the list.
	private async Task<GitHubReply<GitHubCommentReply>?> FindCommentAsync(
		string issue, string comment, GitHubCall call, CancellationToken cancellationToken)
	{
		GitHubIdentity identity = await Identities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);
		GitHubReply<GitHubIssueReply> head = await Client.GetAsync(call, issue, GitHubJsonContext.Default.GitHubIssueReply, cancellationToken)
			.ConfigureAwait(false);
		long last = (Math.Max(0L, head.Body.Comments) + GitHubLimits.PAGE_SIZE - 1) / GitHubLimits.PAGE_SIZE;
		long first = Math.Max(1, last - GitHubLimits.MAX_PAGES + 1);

		// One page more than the bound of a list, for the one that a lagging count leaves out
		for (long page = first; page <= first + GitHubLimits.MAX_PAGES; page++)
		{
			GitHubReply<List<GitHubCommentReply>> comments = await Client.GetAsync(
				call, string.Create(CultureInfo.InvariantCulture, $"{issue}/comments?per_page={GitHubLimits.PAGE_SIZE}&page={page}"),
				GitHubJsonContext.Default.ListGitHubCommentReply, cancellationToken).ConfigureAwait(false);
			GitHubCommentReply? found = comments.Body.Find(candidate =>
				candidate.Body?.Contains(comment, StringComparison.Ordinal) == true && identity.Owns(candidate.User, candidate.PerformedViaGithubApp));
			if (found is not null)
			{
				return new GitHubReply<GitHubCommentReply>(found, comments.Redaction);
			}

			if (comments.Body.Count < GitHubLimits.PAGE_SIZE)
			{
				break;
			}
		}

		return null;
	}
}
