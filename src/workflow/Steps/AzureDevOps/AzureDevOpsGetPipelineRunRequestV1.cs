// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/GetPipelineRun</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="PipelineId">The id of the pipeline.</param>
/// <param name="RunId">The id of the run.</param>
public sealed record AzureDevOpsGetPipelineRunRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	long PipelineId,
	long RunId) : BaseInput;
