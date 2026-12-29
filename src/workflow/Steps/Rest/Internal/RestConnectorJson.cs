// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

using GoldBull.Connections;

namespace GoldBull.Workflow.Steps.Rest.Internal;

// Members are matched by exact name, and an unknown or repeated one fails the document, inside a schema too.
[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
	AllowDuplicateProperties = false,
	RespectNullableAnnotations = true,
	MaxDepth = 64,
	DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	Converters = [typeof(RestPagingStyleConverter), typeof(RestErrorOutcomeConverter)])]
[JsonSerializable(typeof(RestConnectorDefinition))]
internal sealed partial class RestConnectorJsonContext : JsonSerializerContext;

internal sealed class RestPagingStyleConverter() : JsonStringEnumConverter<PagingStyle>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class RestErrorOutcomeConverter() : JsonStringEnumConverter<RestErrorOutcome>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
