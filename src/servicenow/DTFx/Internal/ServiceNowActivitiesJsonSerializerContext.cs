// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.ServiceNow.DTFx.Internal;

/// <summary>
/// The source-generated part of the JSON serialization of the ServiceNow clients that the ServiceNow activities register.
/// </summary>
/// <remarks>
/// Settings with a reflection fallback need a context; this one lists JSON documents only. The types of the client and those of a host are
/// served by the fallback.
/// </remarks>
[JsonSerializable(typeof(JsonNode))]
internal sealed partial class ServiceNowActivitiesJsonSerializerContext : JsonSerializerContext;
