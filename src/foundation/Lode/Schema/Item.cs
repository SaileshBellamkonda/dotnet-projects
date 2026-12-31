// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Schema;

/// <summary>
/// A value that is checked, and where it stands.
/// </summary>
/// <param name="Value">The value.</param>
/// <param name="At">Its position in the validated document.</param>
/// <param name="Path">Its data path, or <see langword="null"/> for the root.</param>
/// <param name="Level">Its nesting level; the root is 1.</param>
internal readonly record struct Item(LodeNode Value, TextPosition At, ValuePath? Path, int Level);
