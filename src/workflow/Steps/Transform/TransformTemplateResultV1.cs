// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The result of <c>Transform/Template</c>.</summary>
/// <param name="Text">
/// The template with each placeholder replaced. Text values are inserted without quotes, numbers and booleans as JSON writes them, objects and arrays as
/// compact JSON, and a missing or <see langword="null"/> value as nothing.
/// </param>
public sealed record TransformTemplateResultV1(string Text) : BaseResult;
