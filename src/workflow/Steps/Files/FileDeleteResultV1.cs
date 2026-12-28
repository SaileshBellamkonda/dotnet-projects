// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The result of <c>Files/Delete</c>.</summary>
/// <param name="Deleted">Whether something was deleted.</param>
public sealed record FileDeleteResultV1(bool Deleted) : BaseResult;
