// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>One transition that an issue or a request can make.</summary>
/// <param name="TransitionId">The id of the transition.</param>
/// <param name="Name">The name of the transition.</param>
/// <param name="ToStatus">The name of the status it leads to, or <see langword="null"/> when Jira does not say it.</param>
public sealed record JiraAvailableTransitionV1(
	string TransitionId,
	string Name,
	string? ToStatus);
