// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>The hubs a user may use, as far as the API said.</summary>
/// <param name="Hubs">The names in the order the API gave them; empty unless <paramref name="Status"/> is <see cref="WorkflowHubListStatus.Listed"/>.</param>
/// <param name="Status">What the API answered.</param>
internal sealed record WorkflowHubList(IReadOnlyList<string> Hubs, WorkflowHubListStatus Status);
