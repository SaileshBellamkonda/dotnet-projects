// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.LogMgmt.Api.Client;

/// <summary>The JSON of the log API: web names, and members without a value left out.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LogSearchRequest))]
[JsonSerializable(typeof(LogExportRequest))]
[JsonSerializable(typeof(LogExportResponse))]
[JsonSerializable(typeof(LogPageResponse))]
[JsonSerializable(typeof(LogEntryResponse))]
[JsonSerializable(typeof(LogHoldRequest))]
[JsonSerializable(typeof(LogHoldReleaseRequest))]
[JsonSerializable(typeof(LogHoldPlacementResponse))]
[JsonSerializable(typeof(IReadOnlyList<LogHoldResponse>))]
[JsonSerializable(typeof(IReadOnlyList<LogPartitionResponse>))]
internal sealed partial class LogSearchApiJsonContext : JsonSerializerContext;
