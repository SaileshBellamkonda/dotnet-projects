// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The result of <c>GitHub/GetWorkflowRun</c>.</summary>
/// <param name="RunId">The id of the run.</param>
/// <param name="Url">The address of the run in the browser.</param>
/// <param name="Status">The status of the run, such as <c>queued</c>, <c>in_progress</c> or <c>completed</c>.</param>
/// <param name="Conclusion">How the run ended, such as <c>success</c> or <c>failure</c>, or <see langword="null"/> while it runs.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
public sealed record GitHubGetWorkflowRunResultV1(
	long RunId,
	string Url,
	string Status,
	string? Conclusion) : BaseResult;
