// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// One place in a rule that reads a variable.
/// </summary>
/// <param name="Path">The variable path, or <see langword="null"/> when the rule computes the path while it runs.</param>
/// <param name="IsInElementContext">
/// <see langword="true"/> when the variable is read inside an element operator such as <c>map</c>, where it names a member of the
/// element and not of the rule's data.
/// </param>
public sealed record JsonLogicVariable(string? Path, bool IsInElementContext);
