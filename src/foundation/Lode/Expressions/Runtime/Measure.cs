// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Expressions.Runtime;

/// <summary>
/// What a computed value holds, which the limits count when it is copied.
/// </summary>
/// <param name="Values">The values, the value itself included.</param>
/// <param name="Levels">The nesting levels; 0 for a scalar.</param>
/// <param name="Units">The bytes, elements, entries and digits.</param>
internal readonly record struct Measure(long Values, int Levels, long Units);
