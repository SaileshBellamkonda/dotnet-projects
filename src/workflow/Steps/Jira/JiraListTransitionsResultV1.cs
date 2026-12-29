// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The result of <c>Jira/ListTransitions</c>.</summary>
/// <param name="Transitions">The transitions that the connection can make from the status of the issue, at most 100 of them.</param>
public sealed record JiraListTransitionsResultV1(
	IReadOnlyList<JiraAvailableTransitionV1> Transitions) : BaseResult;
