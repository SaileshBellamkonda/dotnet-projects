// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The result of <c>GitHub/DispatchWorkflow</c>.</summary>
/// <param name="RunId">The id of the run that was started, or <see langword="null"/> when the service names none.</param>
/// <param name="Url">The address of the run in the browser, or <see langword="null"/> when the service names none.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
public sealed record GitHubDispatchWorkflowResultV1(
	long? RunId,
	string? Url) : BaseResult;
