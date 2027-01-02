// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// The serialization metadata of the results the tool writes as JSON.
/// </summary>
[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	UseStringEnumConverter = true)]
[JsonSerializable(typeof(AffectedTestReport))]
[JsonSerializable(typeof(CheckReport))]
[JsonSerializable(typeof(ImpactReport))]
[JsonSerializable(typeof(InitReport))]
[JsonSerializable(typeof(RefactoringReport))]
[JsonSerializable(typeof(VerifyReport))]
internal sealed partial class ToolJsonContext : JsonSerializerContext;
