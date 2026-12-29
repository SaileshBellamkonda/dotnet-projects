// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>A card of a message.</summary>
/// <param name="ContentType">The media type of the card.</param>
/// <param name="Content">The card, as it is sent.</param>
internal sealed record TeamsAttachment(string ContentType, JsonObject Content);
