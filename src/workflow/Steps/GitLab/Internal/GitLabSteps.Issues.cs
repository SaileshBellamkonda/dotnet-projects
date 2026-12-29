// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>The issue and note steps.</summary>
internal sealed partial class GitLabSteps
{
	private const string CREATE_ISSUE_STEP = "GitLab/CreateIssue";

	private const string GET_ISSUE_STEP = "GitLab/GetIssue";

	private const string UPDATE_ISSUE_STEP = "GitLab/UpdateIssue";

	private const string ADD_NOTE_STEP = "GitLab/AddNote";

	private const string OPENED = "opened";

	private const string CLOSED = "closed";

	/// <inheritdoc />
	public Task<GitLabCreateIssueResultV1> CreateIssueV1Async(
		GitLabCreateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(CREATE_ISSUE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_create_issue", () => CreateAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitLabGetIssueResultV1> GetIssueV1Async(
		GitLabGetIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(GET_ISSUE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_get_issue", () => ReadAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitLabUpdateIssueResultV1> UpdateIssueV1Async(
		GitLabUpdateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(UPDATE_ISSUE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_update_issue", () => UpdateAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitLabAddNoteResultV1> AddNoteV1Async(
		GitLabAddNoteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(ADD_NOTE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_add_note", () => NoteAsync(request, call, cancellationToken), cancellationToken);
	}

	// The path of an issue or a merge request of a project
	private static string ItemPath(string project, string kind, long iid)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iid);
		return string.Create(CultureInfo.InvariantCulture, $"{GitLabPaths.Project(project)}/{kind}/{iid}");
	}

	// GitLab takes the labels as one text, so a comma would make two of one
	private static string? Joined(IReadOnlyList<string>? labels)
		=> labels is null ? null
			: labels.Any(static label => label is null || label.Contains(',', StringComparison.Ordinal))
				? throw new ArgumentException("A label has a name without ','.", nameof(labels))
				: string.Join(',', labels);

	// The number, address and state that every result of an issue holds
	private static (long Iid, string Url, string State) Named(GitLabReply<GitLabIssueReply> issue, GitLabCall call)
		=> issue.Body.Iid > 0
			&& issue.Text(issue.Body.WebUrl, GitLabLimits.MAX_URL_LENGTH) is { } url
			&& issue.Text(issue.Body.State) is { } state
				? (issue.Body.Iid, url, state)
				: throw GitLabClient.NoResult(call);

	private static GitLabCreateIssueResultV1 Created(GitLabReply<GitLabIssueReply> issue, GitLabCall call, bool alreadyExisted)
	{
		(long iid, string url, string state) = Named(issue, call);
		return new GitLabCreateIssueResultV1(iid, url, state, alreadyExisted);
	}

	private async Task<GitLabCreateIssueResultV1> CreateAsync(
		GitLabCreateIssueRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Title);
		string issues = GitLabPaths.Project(request.Project) + "/issues";
		string? labels = Joined(request.Labels);
		string? description = request.Description is null
			? null
			: GitLabQuickActions.Apply(GitLabMarker.Break(request.Description), request.AllowQuickActions);

		if (request.IdempotencyKey is { } key)
		{
			string comment = GitLabMarker.Comment(key);
			long user = await GitLabIdentities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);
			string search = string.Create(
				CultureInfo.InvariantCulture, $"{issues}?author_id={user}&scope=all&state=all&order_by=created_at&sort=desc");

			bool Marked(GitLabIssueReply issue)
				=> issue.Author?.Id == user && issue.Description?.Contains(comment, StringComparison.Ordinal) == true;

			GitLabReply<IReadOnlyList<GitLabIssueReply>> recent = await Client.ListAsync(
				call, search, GitLabJsonContext.Default.ListGitLabIssueReply, GitLabLimits.MAX_ITEMS, Marked, cancellationToken).ConfigureAwait(false);
			if (recent.Body.FirstOrDefault(Marked) is { } found)
			{
				return Created(new GitLabReply<GitLabIssueReply>(found, recent.Redaction), call, alreadyExisted: true);
			}

			description = GitLabMarker.Under(description, comment);
		}

		GitLabReply<GitLabIssueReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, issues, new GitLabNewIssue(request.Title, description, labels), GitLabJsonContext.Default.GitLabNewIssue,
			GitLabJsonContext.Default.GitLabIssueReply, cancellationToken).ConfigureAwait(false);
		return Created(
			new GitLabReply<GitLabIssueReply>(reply.Body ?? throw GitLabClient.NoResult(call), reply.Redaction), call, alreadyExisted: false);
	}

	private async Task<GitLabGetIssueResultV1> ReadAsync(GitLabGetIssueRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		GitLabReply<GitLabIssueReply> issue = await Client.GetAsync(
			call, ItemPath(request.Project, "issues", request.Iid), GitLabJsonContext.Default.GitLabIssueReply, cancellationToken)
			.ConfigureAwait(false);
		(long iid, string url, string state) = Named(issue, call);

		return new GitLabGetIssueResultV1(
			iid,
			url,
			state,
			issue.Text(issue.Body.Title, GitLabLimits.MAX_TITLE_LENGTH),
			issue.Text(issue.Body.Description, GitLabLimits.MAX_DESCRIPTION_LENGTH),
			[.. (issue.Body.Labels ?? []).Take(GitLabLimits.MAX_LABELS).Select(label => issue.Text(label)).OfType<string>()]);
	}

	private async Task<GitLabUpdateIssueResultV1> UpdateAsync(
		GitLabUpdateIssueRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		string? change = request.State switch
		{
			null => null,
			OPENED => "reopen",
			CLOSED => "close",
			_ => throw new ArgumentException($"The state of an issue is '{OPENED}' or '{CLOSED}'.", nameof(request)),
		};

		GitLabReply<GitLabIssueReply?> reply = await Client.SendAsync(
			call, HttpMethod.Put, ItemPath(request.Project, "issues", request.Iid),
			new GitLabIssueChange(request.Title, change, Joined(request.Labels)), GitLabJsonContext.Default.GitLabIssueChange,
			GitLabJsonContext.Default.GitLabIssueReply, cancellationToken).ConfigureAwait(false);
		(long iid, string url, string state) = Named(
			new GitLabReply<GitLabIssueReply>(reply.Body ?? throw GitLabClient.NoResult(call), reply.Redaction), call);

		return new GitLabUpdateIssueResultV1(iid, url, state);
	}

	private async Task<GitLabAddNoteResultV1> NoteAsync(GitLabAddNoteRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Body);
		string kind = request.Target switch
		{
			GitLabNoteTarget.Issue => "issues",
			GitLabNoteTarget.MergeRequest => "merge_requests",
			_ => throw new ArgumentException("A note is added to an issue or a merge request.", nameof(request)),
		};
		string notes = ItemPath(request.Project, kind, request.Iid) + "/notes";
		string body = GitLabQuickActions.Apply(GitLabMarker.Break(request.Body), request.AllowQuickActions);

		if (request.IdempotencyKey is { } key)
		{
			string comment = GitLabMarker.Comment(key);
			long user = await GitLabIdentities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);

			bool Marked(GitLabNoteReply note)
				=> !note.System && note.Author?.Id == user && note.Body?.Contains(comment, StringComparison.Ordinal) == true;

			GitLabReply<IReadOnlyList<GitLabNoteReply>> newest = await Client.ListAsync(
				call, notes + "?sort=desc&order_by=created_at", GitLabJsonContext.Default.ListGitLabNoteReply, GitLabLimits.MAX_ITEMS, Marked,
				cancellationToken).ConfigureAwait(false);
			if (newest.Body.FirstOrDefault(Marked) is { Id: > 0 } found)
			{
				return new GitLabAddNoteResultV1(found.Id, AlreadyExisted: true);
			}

			body = GitLabMarker.Under(body, comment);
		}

		GitLabReply<GitLabNoteReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, notes, new GitLabNewNote(body), GitLabJsonContext.Default.GitLabNewNote,
			GitLabJsonContext.Default.GitLabNoteReply, cancellationToken).ConfigureAwait(false);
		return reply.Body is { Id: > 0 } added
			? new GitLabAddNoteResultV1(added.Id, AlreadyExisted: false)
			: throw GitLabClient.NoResult(call);
	}
}
