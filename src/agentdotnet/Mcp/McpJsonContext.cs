// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// The serialization metadata of the tool results, in the same form as the JSON of the command line tool.
/// </summary>
[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	UseStringEnumConverter = true)]
[JsonSerializable(typeof(AffectedTestReport))]
[JsonSerializable(typeof(CheckReport))]
[JsonSerializable(typeof(ImpactReport))]
[JsonSerializable(typeof(RefactoringReport))]
[JsonSerializable(typeof(VerifyReport))]
internal sealed partial class McpJsonContext : JsonSerializerContext;
