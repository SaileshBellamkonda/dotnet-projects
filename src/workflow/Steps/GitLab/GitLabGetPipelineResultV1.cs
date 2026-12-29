// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The result of <c>GitLab/GetPipeline</c>.</summary>
/// <param name="PipelineId">The id of the pipeline.</param>
/// <param name="Url">The address of the pipeline in the browser.</param>
/// <param name="Status">Where the pipeline is, such as <c>pending</c>, <c>running</c> or <c>success</c>.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that GitLab sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that GitLab sent, with secrets taken out, which need not parse.")]
public sealed record GitLabGetPipelineResultV1(
	long PipelineId,
	string Url,
	string Status) : BaseResult;
