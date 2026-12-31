// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Dashboards;

/// <summary>The generated serialization of the definition format.</summary>
[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	WriteIndented = true,
	IndentSize = 2,
	NewLine = "\n",
	MaxDepth = 32,
	AllowDuplicateProperties = false,
	RespectNullableAnnotations = true)]
[JsonSerializable(typeof(DashboardDefinition))]
internal sealed partial class DashboardJsonContext : JsonSerializerContext;
