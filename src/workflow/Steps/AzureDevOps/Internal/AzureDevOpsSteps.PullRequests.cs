// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>The pull request and thread steps.</summary>
internal sealed partial class AzureDevOpsSteps
{
	private const string CREATE_PULL_REQUEST_STEP = "AzureDevOps/CreatePullRequest";

	private const string GET_PULL_REQUEST_STEP = "AzureDevOps/GetPullRequest";

	private const string ADD_THREAD_STEP = "AzureDevOps/AddPullRequestThread";

	// The values of Azure DevOps for a comment that a person or a program wrote and for a thread that is not resolved
	private const int TEXT_COMMENT = 1;

	private const int ACTIVE_THREAD = 1;

	/// <inheritdoc />
	public Task<AzureDevOpsCreatePullRequestResultV1> CreatePullRequestV1Async(
		AzureDevOpsCreatePullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(CREATE_PULL_REQUEST_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_create_pull_request", () => OpenAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<AzureDevOpsGetPullRequestResultV1> GetPullRequestV1Async(
		AzureDevOpsGetPullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(GET_PULL_REQUEST_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_get_pull_request", () => ReadPullRequestAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<AzureDevOpsAddPullRequestThreadResultV1> AddPullRequestThreadV1Async(
		AzureDevOpsAddPullRequestThreadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(ADD_THREAD_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_add_pull_request_thread", () => ThreadAsync(request, call, cancellationToken), cancellationToken);
	}

	// The part of a path that the requests of a repository share
	private static string Repository(string project, string repository)
		=> $"{AzureDevOpsPaths.Segment(project)}/_apis/git/repositories/{AzureDevOpsPaths.Segment(repository)}";

	private static string PullRequestPath(string project, string repository, string kind, long id)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
		return string.Create(CultureInfo.InvariantCulture, $"{Repository(project, repository)}/{kind}/{id}");
	}

	// The id, address and status that every result of a pull request holds. Azure DevOps names no address for the browser, so it is built from
	// the address of the organization and the names in the answer.
	private static (long Id, string Url, string Status) Named(
		AzureDevOpsReply<AzureDevOpsPullRequestReply> pullRequest, AzureDevOpsCall call)
		=> pullRequest.Body is { PullRequestId: > 0, Repository: { Name: { } repository, Project.Name: { } project } }
			&& pullRequest.BaseAddress is { } organization
			&& pullRequest.Text(project) is { } projectName
			&& pullRequest.Text(repository) is { } repositoryName
			&& pullRequest.Text(pullRequest.Body.Status) is { } status
				? (pullRequest.Body.PullRequestId,
					string.Create(
						CultureInfo.InvariantCulture,
						$"{organization.GetLeftPart(UriPartial.Path).TrimEnd('/')}/{Uri.EscapeDataString(projectName)}/_git/{Uri.EscapeDataString(repositoryName)}/pullrequest/{pullRequest.Body.PullRequestId}"),
					status)
				: throw AzureDevOpsClient.NoResult(call);

	private static AzureDevOpsCreatePullRequestResultV1 Opened(
		AzureDevOpsReply<AzureDevOpsPullRequestReply> pullRequest, AzureDevOpsCall call, bool alreadyExisted)
	{
		(long id, string url, string status) = Named(pullRequest, call);
		return new AzureDevOpsCreatePullRequestResultV1(id, url, status, alreadyExisted);
	}

	private async Task<AzureDevOpsCreatePullRequestResultV1> OpenAsync(
		AzureDevOpsCreatePullRequestRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Title);
		string source = AzureDevOpsRefs.Full(request.SourceBranch);
		string target = AzureDevOpsRefs.Full(request.TargetBranch);
		string pullRequests = Repository(request.Project, request.Repository) + "/pullrequests";

		// Azure DevOps takes one active pull request for two branches, so an open one is the one of an earlier run
		string search = $"{pullRequests}?searchCriteria.sourceRefName={Uri.EscapeDataString(source)}"
			+ $"&searchCriteria.targetRefName={Uri.EscapeDataString(target)}&searchCriteria.status=active";
		AzureDevOpsReply<AzureDevOpsList<AzureDevOpsPullRequestReply>> open = await Client.GetAsync(
			call, search, AzureDevOpsJsonContext.Default.AzureDevOpsListAzureDevOpsPullRequestReply, cancellationToken).ConfigureAwait(false);

		// A fork can have branches of the same names
		AzureDevOpsPullRequestReply? found = (open.Body.Value ?? throw AzureDevOpsClient.NoResult(call)).FirstOrDefault(
			pullRequest => pullRequest.ForkSource is null
				&& string.Equals(pullRequest.SourceRefName, source, StringComparison.Ordinal)
				&& string.Equals(pullRequest.TargetRefName, target, StringComparison.Ordinal));
		if (found is not null)
		{
			return Opened(
				new AzureDevOpsReply<AzureDevOpsPullRequestReply>(found, open.Redaction, BaseAddress: open.BaseAddress), call, alreadyExisted: true);
		}

		// The description is Markdown and goes as it is written
		AzureDevOpsReply<AzureDevOpsPullRequestReply?> created = await Client.SendAsync(
			call, HttpMethod.Post, pullRequests, new AzureDevOpsNewPullRequest(source, target, request.Title, request.Description),
			AzureDevOpsJsonContext.Default.AzureDevOpsNewPullRequest, AzureDevOpsJsonContext.Default.AzureDevOpsPullRequestReply,
			cancellationToken).ConfigureAwait(false);
		return created.Body is { } opened
			? Opened(
				new AzureDevOpsReply<AzureDevOpsPullRequestReply>(opened, created.Redaction, BaseAddress: created.BaseAddress), call,
				alreadyExisted: false)
			: throw AzureDevOpsClient.NoResult(call);
	}

	private async Task<AzureDevOpsGetPullRequestResultV1> ReadPullRequestAsync(
		AzureDevOpsGetPullRequestRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		AzureDevOpsReply<AzureDevOpsPullRequestReply> pullRequest = await Client.GetAsync(
			call, PullRequestPath(request.Project, request.Repository, "pullrequests", request.PullRequestId),
			AzureDevOpsJsonContext.Default.AzureDevOpsPullRequestReply, cancellationToken).ConfigureAwait(false);
		(long id, string url, string status) = Named(pullRequest, call);

		return new AzureDevOpsGetPullRequestResultV1(
			id,
			url,
			status,
			pullRequest.Text(pullRequest.Body.Title, AzureDevOpsLimits.MAX_TITLE_LENGTH),
			pullRequest.Body.IsDraft,
			AzureDevOpsRefs.Short(pullRequest.Text(pullRequest.Body.SourceRefName)),
			AzureDevOpsRefs.Short(pullRequest.Text(pullRequest.Body.TargetRefName)));
	}

	private async Task<AzureDevOpsAddPullRequestThreadResultV1> ThreadAsync(
		AzureDevOpsAddPullRequestThreadRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Text);
		string threads = PullRequestPath(request.Project, request.Repository, "pullRequests", request.PullRequestId) + "/threads";

		// The text is Markdown and goes as it is written, but for what would claim a key
		string text = AzureDevOpsMarker.Break(request.Text);

		if (request.IdempotencyKey is { } key)
		{
			string marker = IdempotencyMarker.For(key);
			Guid me = await AzureDevOpsIdentities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);
			AzureDevOpsReply<AzureDevOpsList<AzureDevOpsThreadReply>> existing = await Client.GetAsync(
				call, threads, AzureDevOpsJsonContext.Default.AzureDevOpsListAzureDevOpsThreadReply, cancellationToken).ConfigureAwait(false);
			AzureDevOpsThreadReply? found = (existing.Body.Value ?? throw AzureDevOpsClient.NoResult(call)).FirstOrDefault(
				thread => thread is { Id: > 0, IsDeleted: false }
					&& thread.Comments?.Any(comment => Guid.TryParse(comment.Author?.Id, out Guid author)
						&& author == me
						&& comment.Content?.Contains(marker, StringComparison.OrdinalIgnoreCase) == true) == true);
			if (found is not null)
			{
				return new AzureDevOpsAddPullRequestThreadResultV1(found.Id, AlreadyExisted: true);
			}

			// A comment of HTML, which Markdown does not show
			text = $"{text}\n\n<!-- {marker} -->";
		}

		AzureDevOpsReply<AzureDevOpsThreadReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, threads, new AzureDevOpsNewThread([new AzureDevOpsNewThreadComment(0, text, TEXT_COMMENT)], ACTIVE_THREAD),
			AzureDevOpsJsonContext.Default.AzureDevOpsNewThread, AzureDevOpsJsonContext.Default.AzureDevOpsThreadReply, cancellationToken)
			.ConfigureAwait(false);
		return reply.Body is { Id: > 0 } added
			? new AzureDevOpsAddPullRequestThreadResultV1(added.Id, AlreadyExisted: false)
			: throw AzureDevOpsClient.NoResult(call);
	}
}
