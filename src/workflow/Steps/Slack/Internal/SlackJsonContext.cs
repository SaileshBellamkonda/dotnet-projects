// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>The source generated JSON of the Slack Web API, whose member names are in snake case.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SlackMessageBody))]
[JsonSerializable(typeof(SlackReply))]
[JsonSerializable(typeof(SlackMessageReply))]
[JsonSerializable(typeof(SlackUserReply))]
internal sealed partial class SlackJsonContext : JsonSerializerContext;
