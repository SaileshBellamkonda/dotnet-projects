// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/AddPullRequestThread</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="Repository">The name or id of the repository in the project.</param>
/// <param name="PullRequestId">The id of the pull request.</param>
/// <param name="Text">The text.</param>
/// <param name="IdempotencyKey">
/// A key that names this thread, or <see langword="null"/> for none. With one, a later run of the step finds what it created before and creates nothing.
/// </param>
public sealed record AzureDevOpsAddPullRequestThreadRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	string Repository,
	long PullRequestId,
	string Text,
	string? IdempotencyKey = null) : BaseInput;
