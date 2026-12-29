// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The result of <c>GitHub/GetIssue</c>.</summary>
/// <param name="Number">The number of the issue in the repository.</param>
/// <param name="Url">The address of the issue in the browser.</param>
/// <param name="State">The state of the issue, <c>open</c> or <c>closed</c>.</param>
/// <param name="Title">The title, cut to a bounded length, or <see langword="null"/> when GitHub names none.</param>
/// <param name="Body">The text of the issue, cut to a bounded length, or <see langword="null"/> for none.</param>
/// <param name="Labels">The names of the labels, of which a bounded number is kept.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
public sealed record GitHubGetIssueResultV1(
	long Number,
	string Url,
	string State,
	string? Title,
	string? Body,
	IReadOnlyList<string> Labels) : BaseResult;
