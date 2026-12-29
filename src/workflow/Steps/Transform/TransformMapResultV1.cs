// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The result of <c>Transform/Map</c>.</summary>
/// <param name="Value">What the expression gives, which can be <see langword="null"/>.</param>
public sealed record TransformMapResultV1(JsonNode? Value) : BaseResult;
