// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.DTFx.Activities.Http.Internal;

/// <summary>
/// The source-generated part of the JSON serialization of the HTTP client that the JSON HTTP activities register.
/// </summary>
/// <remarks>
/// Lists the type the activities themselves send and read. A host's own types are served by the reflection fallback of the settings.
/// </remarks>
[JsonSerializable(typeof(JsonNode))]
internal sealed partial class HttpActivitiesJsonSerializerContext : JsonSerializerContext;
