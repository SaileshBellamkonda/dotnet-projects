// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/RunPipeline</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="PipelineId">The id of the pipeline.</param>
/// <param name="Branch">The name of the branch to run on, or <see langword="null"/> for the default branch of the pipeline.</param>
/// <param name="TemplateParameters">The parameters of the pipeline.</param>
/// <param name="Variables">The variables of the run that may be set when it is queued.</param>
public sealed record AzureDevOpsRunPipelineRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	long PipelineId,
	string? Branch = null,
	IReadOnlyDictionary<string, string>? TemplateParameters = null,
	IReadOnlyDictionary<string, string>? Variables = null) : BaseInput;
