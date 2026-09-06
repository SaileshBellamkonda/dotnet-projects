// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The bounds of one inventory file that the parsers enforce.
/// </summary>
/// <param name="MaxEntries">The most entries.</param>
/// <param name="MaxFieldChars">The most characters of a field.</param>
internal readonly record struct InventoryLimits(int MaxEntries, int MaxFieldChars);
