// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The result of <c>AzureDevOps/CreateWorkItem</c>.</summary>
/// <param name="WorkItemId">The id of the work item.</param>
/// <param name="Url">The address of the work item in the browser.</param>
/// <param name="State">The state, such as <c>New</c> or <c>Active</c>; which states there are depends on the process.</param>
/// <param name="AlreadyExisted">Whether the step found one and created nothing.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that Azure DevOps sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that Azure DevOps sent, with secrets taken out, which need not parse.")]
public sealed record AzureDevOpsCreateWorkItemResultV1(
	long WorkItemId,
	string Url,
	string State,
	bool AlreadyExisted) : BaseResult;
