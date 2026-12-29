// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>The result of <c>Teams/PostWebhookCard</c>. A webhook names no message, so there is no id to keep.</summary>
/// <param name="StatusCode">The HTTP status that accepted the card.</param>
public sealed record TeamsPostWebhookCardResultV1(
	int StatusCode) : BaseResult;
