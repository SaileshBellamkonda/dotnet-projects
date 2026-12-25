// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.Workflow.Store.Internal;

/// <summary>The source-generated serialization of what the in-memory store writes as JSON.</summary>
[JsonSerializable(typeof(ContinuationTokenPayload))]
internal sealed partial class InMemoryJsonSerializerContext : JsonSerializerContext;
