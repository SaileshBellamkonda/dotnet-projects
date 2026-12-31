// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Finds the entry of a registry that a tag names.
/// </summary>
/// <param name="utf8Tag">The tag as UTF-8, without <c>@</c>.</param>
/// <returns>The index of the entry, or -1 when the registry does not hold the tag.</returns>
/// <remarks>
/// <para>
/// Supports the code that the source generator emits. It is not for direct use.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public delegate int LodeTagSwitch(ReadOnlySpan<byte> utf8Tag);
