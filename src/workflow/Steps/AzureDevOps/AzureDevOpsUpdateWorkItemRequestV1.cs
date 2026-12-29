// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/UpdateWorkItem</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="WorkItemId">The id of the work item.</param>
/// <param name="Title">The new title, or <see langword="null"/> to keep the title.</param>
/// <param name="State">The new state, or <see langword="null"/> to keep the state.</param>
/// <param name="Tags">
/// The tags that replace those of the work item, or <see langword="null"/> to keep them. An empty list removes all. The tags that name idempotency
/// keys, which start with <c>gb-idem-</c>, stay as they are, and such a tag in this list is left out. A tag holds no <c>;</c> or <c>,</c>.
/// </param>
/// <param name="ExpectedRev">
/// The revision the change is for, so that a later change is not overwritten; <see langword="null"/> to change whatever is there.
/// </param>
public sealed record AzureDevOpsUpdateWorkItemRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	long WorkItemId,
	string? Title = null,
	string? State = null,
	IReadOnlyList<string>? Tags = null,
	long? ExpectedRev = null) : BaseInput;
