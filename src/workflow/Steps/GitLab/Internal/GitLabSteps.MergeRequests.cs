// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>The merge request steps.</summary>
internal sealed partial class GitLabSteps
{
	private const string CREATE_MERGE_REQUEST_STEP = "GitLab/CreateMergeRequest";

	private const string GET_MERGE_REQUEST_STEP = "GitLab/GetMergeRequest";

	/// <inheritdoc />
	public Task<GitLabCreateMergeRequestResultV1> CreateMergeRequestV1Async(
		GitLabCreateMergeRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(CREATE_MERGE_REQUEST_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_create_merge_request", () => OpenAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitLabGetMergeRequestResultV1> GetMergeRequestV1Async(
		GitLabGetMergeRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(GET_MERGE_REQUEST_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_get_merge_request", () => ReadMergeAsync(request, call, cancellationToken), cancellationToken);
	}

	// The number, address and state that every result of a merge request holds
	private static (long Iid, string Url, string State) Named(GitLabReply<GitLabMergeReply> merge, GitLabCall call)
		=> merge.Body.Iid > 0
			&& merge.Text(merge.Body.WebUrl, GitLabLimits.MAX_URL_LENGTH) is { } url
			&& merge.Text(merge.Body.State) is { } state
				? (merge.Body.Iid, url, state)
				: throw GitLabClient.NoResult(call);

	private static GitLabCreateMergeRequestResultV1 Opened(GitLabReply<GitLabMergeReply> merge, GitLabCall call, bool alreadyExisted)
	{
		(long iid, string url, string state) = Named(merge, call);
		return new GitLabCreateMergeRequestResultV1(iid, url, state, alreadyExisted);
	}

	private async Task<GitLabCreateMergeRequestResultV1> OpenAsync(
		GitLabCreateMergeRequestRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Title);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.SourceBranch);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.TargetBranch);
		string merges = GitLabPaths.Project(request.Project) + "/merge_requests";

		// The list of a project holds the merge requests from its forks, whose branches may have the same names
		bool SameBranches(GitLabMergeReply merge)
			=> merge.SourceProjectId == merge.TargetProjectId
				&& string.Equals(merge.SourceBranch, request.SourceBranch, StringComparison.Ordinal)
				&& string.Equals(merge.TargetBranch, request.TargetBranch, StringComparison.Ordinal);

		string search = $"{merges}?source_branch={Uri.EscapeDataString(request.SourceBranch)}"
			+ $"&target_branch={Uri.EscapeDataString(request.TargetBranch)}&state={OPENED}&scope=all";
		GitLabReply<IReadOnlyList<GitLabMergeReply>> open = await Client.ListAsync(
			call, search, GitLabJsonContext.Default.ListGitLabMergeReply, GitLabLimits.MAX_ITEMS, SameBranches, cancellationToken)
			.ConfigureAwait(false);
		if (open.Body.FirstOrDefault(SameBranches) is { } found)
		{
			return Opened(new GitLabReply<GitLabMergeReply>(found, open.Redaction), call, alreadyExisted: true);
		}

		string? description = request.Description is null
			? null
			: GitLabQuickActions.Apply(request.Description, request.AllowQuickActions);
		GitLabReply<GitLabMergeReply?> created = await Client.SendAsync(
			call, HttpMethod.Post, merges,
			new GitLabNewMerge(request.Title, request.SourceBranch, request.TargetBranch, description),
			GitLabJsonContext.Default.GitLabNewMerge, GitLabJsonContext.Default.GitLabMergeReply, cancellationToken).ConfigureAwait(false);
		return created.Body is { } merge
			? Opened(new GitLabReply<GitLabMergeReply>(merge, created.Redaction), call, alreadyExisted: false)
			: throw GitLabClient.NoResult(call);
	}

	private async Task<GitLabGetMergeRequestResultV1> ReadMergeAsync(
		GitLabGetMergeRequestRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		GitLabReply<GitLabMergeReply> merge = await Client.GetAsync(
			call, ItemPath(request.Project, "merge_requests", request.Iid), GitLabJsonContext.Default.GitLabMergeReply, cancellationToken)
			.ConfigureAwait(false);
		(long iid, string url, string state) = Named(merge, call);

		return new GitLabGetMergeRequestResultV1(
			iid,
			url,
			state,
			merge.Text(merge.Body.Title, GitLabLimits.MAX_TITLE_LENGTH),
			merge.Body.Draft,
			merge.Body.State == "merged",
			merge.Text(merge.Body.SourceBranch),
			merge.Text(merge.Body.TargetBranch));
	}
}
