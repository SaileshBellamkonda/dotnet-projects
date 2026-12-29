// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The input of <c>GitLab/RunPipeline</c>.</summary>
/// <param name="Connection">The name of a <c>gitlab</c> connection.</param>
/// <param name="Project">The id of the project, or its path such as <c>group/project</c>.</param>
/// <param name="Ref">The branch or tag to run on.</param>
/// <param name="Variables">The variables of the pipeline.</param>
public sealed record GitLabRunPipelineRequestV1(
	[ConnectionName("gitlab")] string Connection,
	string Project,
	string Ref,
	IReadOnlyDictionary<string, string>? Variables = null) : BaseInput;
