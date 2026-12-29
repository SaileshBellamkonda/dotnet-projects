// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The result of <c>AzureDevOps/GetPipelineRun</c>.</summary>
/// <param name="PipelineId">The id of the pipeline.</param>
/// <param name="RunId">The id of the run.</param>
/// <param name="Url">The address of the run in the browser.</param>
/// <param name="State">Where the run is, such as <c>inProgress</c> or <c>completed</c>.</param>
/// <param name="Result">
/// How a completed run ended, such as <c>succeeded</c>, <c>failed</c> or <c>canceled</c>; <see langword="null"/> before that.
/// </param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that Azure DevOps sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that Azure DevOps sent, with secrets taken out, which need not parse.")]
public sealed record AzureDevOpsGetPipelineRunResultV1(
	long PipelineId,
	long RunId,
	string Url,
	string State,
	string? Result) : BaseResult;
