// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Source-generated <see cref="JsonSerializerContext"/> for the small set of plain types this project
/// serializes (tag dictionaries, query continuation tokens, worker definitions and steps), so JSON (de)serialization stays
/// trim/AOT-safe: this project is built with the trim and AOT analyzers on.
/// </summary>
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(ContinuationTokenPayload))]
[JsonSerializable(typeof(WorkflowDefinitionDescriptor[]))]
[JsonSerializable(typeof(WorkflowStepDescriptor[]))]
internal sealed partial class WorkflowJsonSerializerContext : JsonSerializerContext;
