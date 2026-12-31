// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// A map, list or tag payload that is open while its content is read.
/// </summary>
/// <remarks>
/// <para>
/// The parser keeps the open frames in a list, so that nesting uses no call stack.
/// </para>
/// </remarks>
internal abstract class Frame
{
	/// <summary>Gets the level of a map or list, or that of the payload of a tag.</summary>
	/// <value>The root is level 1.</value>
	public required int Depth { get; init; }
}
