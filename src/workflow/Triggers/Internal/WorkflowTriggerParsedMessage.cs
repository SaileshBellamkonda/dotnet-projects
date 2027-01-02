// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>A message that passed the checks, as the action of a subscription works with it.</summary>
/// <param name="Event">The message as a workflow receives it.</param>
/// <param name="Document">The event as the expressions see it.</param>
/// <param name="Key">The value by which a repeated message is known.</param>
/// <param name="Input">The workflow input or event data as JSON text, or <see langword="null"/> when the projection gives nothing.</param>
internal sealed record WorkflowTriggerParsedMessage(WorkflowMessageEvent Event, JsonNode Document, string Key, string? Input);
