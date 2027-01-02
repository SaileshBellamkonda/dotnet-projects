// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Schema;

/// <summary>Why a schema or a value is refused.</summary>
/// <param name="Path">Where: property names joined by dots with array indices in brackets, empty for the whole document.</param>
/// <param name="Rule">What is broken, as fixed text.</param>
public sealed record JsonSchemaViolation(string Path, string Rule);
