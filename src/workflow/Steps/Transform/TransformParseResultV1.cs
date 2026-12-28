// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The result of <c>Transform/Parse</c>.</summary>
/// <param name="Value">
/// The parsed value. CSV with a header gives an array of objects, CSV without one an array of arrays, all cells text. XML gives an object with the
/// root element as its only member, attributes as <c>@name</c>, text beside them as <c>#text</c> and repeated elements as arrays.
/// </param>
/// <param name="Count">The number of items when <paramref name="Value"/> is an array, 0 when it is <see langword="null"/>, otherwise 1.</param>
public sealed record TransformParseResultV1(JsonNode? Value, int Count) : BaseResult;
