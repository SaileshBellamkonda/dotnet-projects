// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The input of <c>GitHub/DispatchWorkflow</c>.</summary>
/// <param name="Connection">The name of a <c>github</c> connection.</param>
/// <param name="Owner">The user or organization that owns the repository.</param>
/// <param name="Repository">The name of the repository.</param>
/// <param name="Workflow">The file name of the workflow, such as <c>build.yml</c>, or its id.</param>
/// <param name="Ref">The branch or tag to run on.</param>
/// <param name="Inputs">The inputs of the workflow, or <see langword="null"/> for none. Do not put a secret into them.</param>
public sealed record GitHubDispatchWorkflowRequestV1(
	[ConnectionName("github")] string Connection,
	string Owner,
	string Repository,
	string Workflow,
	string Ref,
	IReadOnlyDictionary<string, string>? Inputs = null) : BaseInput;
