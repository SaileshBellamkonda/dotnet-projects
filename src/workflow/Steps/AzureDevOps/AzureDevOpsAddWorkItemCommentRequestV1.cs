// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/AddWorkItemComment</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="WorkItemId">The id of the work item.</param>
/// <param name="Text">The text.</param>
/// <param name="IdempotencyKey">
/// A key that names this comment, or <see langword="null"/> for none. With one, a later run of the step finds what it created before and creates nothing.
/// </param>
public sealed record AzureDevOpsAddWorkItemCommentRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	long WorkItemId,
	string Text,
	string? IdempotencyKey = null) : BaseInput;
