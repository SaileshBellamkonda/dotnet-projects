// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The result of <c>AzureDevOps/GetWorkItem</c>.</summary>
/// <param name="WorkItemId">The id of the work item.</param>
/// <param name="Url">The address of the work item in the browser.</param>
/// <param name="State">The state, such as <c>New</c> or <c>Active</c>; which states there are depends on the process.</param>
/// <param name="Rev">The revision, which <c>AzureDevOps/UpdateWorkItem</c> takes as <c>ExpectedRev</c>.</param>
/// <param name="Type">The type of the work item.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">
/// The description as Azure DevOps stores it: HTML, or Markdown for a field that was switched to it. It is not plain text.
/// </param>
/// <param name="Tags">The tags.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that Azure DevOps sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that Azure DevOps sent, with secrets taken out, which need not parse.")]
public sealed record AzureDevOpsGetWorkItemResultV1(
	long WorkItemId,
	string Url,
	string State,
	long Rev,
	string? Type,
	string? Title,
	string? Description,
	IReadOnlyList<string> Tags) : BaseResult;
