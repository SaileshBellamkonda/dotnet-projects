// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// The serialization metadata of the harness.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Measurement))]
[JsonSerializable(typeof(FaultSet))]
[JsonSerializable(typeof(TruthSet))]
[JsonSerializable(typeof(SelectionReport))]
[JsonSerializable(typeof(AgentRun))]
internal sealed partial class EvaluationJsonContext : JsonSerializerContext;
