// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The input of <c>Transform/Map</c>.</summary>
/// <param name="Input">The value to reshape.</param>
/// <param name="Expression">The JMESPath expression that builds the new value.</param>
public sealed record TransformMapRequestV1(JsonNode Input, string Expression) : BaseInput;
