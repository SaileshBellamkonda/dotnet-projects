// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/CreateWorkItem</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="Type">The type of the work item, such as <c>Task</c> or <c>Bug</c>.</param>
/// <param name="Title">The title, which is plain text.</param>
/// <param name="Description">
/// The description as plain text, or <see langword="null"/> for none. The step encodes it for the field, which holds HTML, and keeps its line breaks.
/// </param>
/// <param name="Tags">
/// The tags of the work item. A tag holds no <c>;</c> or <c>,</c>. One that starts with <c>gb-idem-</c> is left out, because such a tag names an
/// idempotency key.
/// </param>
/// <param name="IdempotencyKey">
/// A key that names this work item, or <see langword="null"/> for none. With one, the work item gets a tag that names the key, and a later run of the
/// step finds what it created before and creates nothing.
/// </param>
public sealed record AzureDevOpsCreateWorkItemRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	string Type,
	string Title,
	string? Description = null,
	IReadOnlyList<string>? Tags = null,
	string? IdempotencyKey = null) : BaseInput;
