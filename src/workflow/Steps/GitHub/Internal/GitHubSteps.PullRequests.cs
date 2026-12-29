// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>The pull request steps.</summary>
internal sealed partial class GitHubSteps
{
	private const string CREATE_PULL_REQUEST_STEP = "GitHub/CreatePullRequest";

	private const string GET_PULL_REQUEST_STEP = "GitHub/GetPullRequest";

	/// <inheritdoc />
	public Task<GitHubCreatePullRequestResultV1> CreatePullRequestV1Async(
		GitHubCreatePullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(CREATE_PULL_REQUEST_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_create_pull_request", () => OpenAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitHubGetPullRequestResultV1> GetPullRequestV1Async(
		GitHubGetPullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(GET_PULL_REQUEST_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_get_pull_request", () => ReadPullAsync(request, call, cancellationToken), cancellationToken);
	}

	// The number, address and state that every result of a pull request holds
	private static (long Number, string Url, string State) Named(GitHubReply<GitHubPullReply> pull, GitHubCall call)
		=> pull.Body.Number > 0
			&& pull.Text(pull.Body.HtmlUrl, GitHubLimits.MAX_URL_LENGTH) is { } url
			&& pull.Text(pull.Body.State) is { } state
				? (pull.Body.Number, url, state)
				: throw GitHubClient.NoResult(call);

	private static GitHubCreatePullRequestResultV1 Opened(GitHubReply<GitHubPullReply> pull, GitHubCall call, bool alreadyExisted)
	{
		(long number, string url, string state) = Named(pull, call);
		return new GitHubCreatePullRequestResultV1(number, url, state, alreadyExisted);
	}

	private async Task<GitHubCreatePullRequestResultV1> OpenAsync(
		GitHubCreatePullRequestRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Title);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.HeadBranch);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.BaseBranch);
		string pulls = GitHubPaths.Repository(request.Owner, request.Repository) + "/pulls";

		// The name of a branch cannot hold ':', so one marks the owner of a fork
		int colon = request.HeadBranch.IndexOf(':', StringComparison.Ordinal);
		string owner = colon < 0 ? request.Owner : request.HeadBranch[..colon];
		string branch = request.HeadBranch[(colon + 1)..];

		// GitHub passes over a filter it cannot read and lists everything, so what it lists is compared
		bool SameBranches(GitHubPullReply pull)
			=> pull.Head?.Label?.Split(':', 2) is [string headOwner, string headBranch]
				&& string.Equals(headOwner, owner, StringComparison.OrdinalIgnoreCase)
				&& string.Equals(headBranch, branch, StringComparison.Ordinal)
				&& string.Equals(pull.Base?.Ref, request.BaseBranch, StringComparison.Ordinal);

		string search = $"{pulls}?head={Uri.EscapeDataString($"{owner}:{branch}")}&base={Uri.EscapeDataString(request.BaseBranch)}&state={OPEN}";
		GitHubReply<IReadOnlyList<GitHubPullReply>> open = await Client.ListAsync(
			call, search, GitHubJsonContext.Default.ListGitHubPullReply, GitHubLimits.MAX_ITEMS, SameBranches, cancellationToken)
			.ConfigureAwait(false);
		if (open.Body.FirstOrDefault(SameBranches) is { } found)
		{
			return Opened(new GitHubReply<GitHubPullReply>(found, open.Redaction), call, alreadyExisted: true);
		}

		GitHubReply<GitHubPullReply?> created = await Client.SendAsync(
			call, HttpMethod.Post, pulls,
			new GitHubNewPull(request.Title, request.HeadBranch, request.BaseBranch, request.Body, request.Draft),
			GitHubJsonContext.Default.GitHubNewPull, GitHubJsonContext.Default.GitHubPullReply, cancellationToken).ConfigureAwait(false);
		return created.Body is { } pull
			? Opened(new GitHubReply<GitHubPullReply>(pull, created.Redaction), call, alreadyExisted: false)
			: throw GitHubClient.NoResult(call);
	}

	private async Task<GitHubGetPullRequestResultV1> ReadPullAsync(
		GitHubGetPullRequestRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Number);
		string path = string.Create(
			CultureInfo.InvariantCulture, $"{GitHubPaths.Repository(request.Owner, request.Repository)}/pulls/{request.Number}");

		GitHubReply<GitHubPullReply> pull = await Client.GetAsync(
			call, path, GitHubJsonContext.Default.GitHubPullReply, cancellationToken).ConfigureAwait(false);
		(long number, string url, string state) = Named(pull, call);
		return new GitHubGetPullRequestResultV1(
			number,
			url,
			state,
			pull.Text(pull.Body.Title, GitHubLimits.MAX_TITLE_LENGTH),
			pull.Body.Draft,
			pull.Body.Merged ?? !string.IsNullOrEmpty(pull.Body.MergedAt),
			pull.Text(pull.Body.Head?.Ref),
			pull.Text(pull.Body.Base?.Ref));
	}
}
