// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>The input of <c>Teams/PostWebhookCard</c>: a card or a text, one of the two.</summary>
/// <param name="Connection">The name of a <c>teamswebhook</c> connection.</param>
/// <param name="Card">
/// An Adaptive Card, or <see langword="null"/> when <paramref name="Text"/> is given. It is sent as it is, so do not put data you do not trust into
/// it.
/// </param>
/// <param name="Text">A text that is shown as a card of its own, or <see langword="null"/> when <paramref name="Card"/> is given.</param>
public sealed record TeamsPostWebhookCardRequestV1(
	[ConnectionName("teamswebhook")] string Connection,
	JsonObject? Card = null,
	string? Text = null) : BaseInput;
