// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.Dashboards;

/// <summary>The JSON of what the dashboard endpoints and the browser send each other.</summary>
[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	UseStringEnumConverter = true,
	MaxDepth = 40,
	AllowDuplicateProperties = false,
	RespectNullableAnnotations = true,
	RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(Dashboard))]
[JsonSerializable(typeof(DashboardDefinition))]
[JsonSerializable(typeof(IReadOnlyList<DashboardSummary>))]
[JsonSerializable(typeof(IReadOnlyList<DashboardShare>))]
[JsonSerializable(typeof(IReadOnlyList<DashboardRevision>))]
[JsonSerializable(typeof(DashboardPreference))]
[JsonSerializable(typeof(DashboardCopyRequest))]
[JsonSerializable(typeof(DashboardProblem))]
public sealed partial class DashboardHttpJsonContext : JsonSerializerContext;
