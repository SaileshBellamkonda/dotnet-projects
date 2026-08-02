// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Http;

/// <summary>
/// Describes the JSON document types that a registration of <see cref="IJsonHttpClient"/> without settings sends and reads.
/// </summary>
/// <remarks>
/// Source generated with the web defaults, so that the client needs no reflection and keeps camel case names, case-insensitive reading and numbers
/// read from text.
/// </remarks>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(JsonNode))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(JsonArray))]
[JsonSerializable(typeof(JsonValue))]
[JsonSerializable(typeof(JsonDocument))]
internal sealed partial class JsonDomSerializerContext : JsonSerializerContext;
