// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The result of <c>GitLab/GetIssue</c>.</summary>
/// <param name="Iid">The number of the issue in the project, which GitLab calls <c>iid</c>.</param>
/// <param name="Url">The address of the issue in the browser.</param>
/// <param name="State">The state: <c>opened</c> or <c>closed</c>.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The text as Markdown.</param>
/// <param name="Labels">The labels.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that GitLab sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that GitLab sent, with secrets taken out, which need not parse.")]
public sealed record GitLabGetIssueResultV1(
	long Iid,
	string Url,
	string State,
	string? Title,
	string? Description,
	IReadOnlyList<string> Labels) : BaseResult;
