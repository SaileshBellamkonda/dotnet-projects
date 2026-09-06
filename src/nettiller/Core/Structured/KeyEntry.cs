// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// One validated entry of <see cref="StructuredDiffOptions.KeyPaths"/>: the glob of the lists and the pointers that make up the key of their rows.
/// </summary>
/// <param name="Glob">The glob of the list location.</param>
/// <param name="Pointers">The row-relative key pointers as written, in order.</param>
/// <param name="Tokens">The unescaped tokens of each key pointer, in the same order.</param>
internal sealed record KeyEntry(PointerGlob Glob, string[] Pointers, string[][] Tokens);
