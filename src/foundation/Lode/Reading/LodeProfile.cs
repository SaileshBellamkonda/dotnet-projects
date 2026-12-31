// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// The part of the language that a reader accepts.
/// </summary>
public enum LodeProfile
{
	/// <summary>Literals, tags, lists, maps, blocks and dotted keys; nothing is evaluated.</summary>
	Data = 0,

	/// <summary>The data profile plus expressions, references, imports and types.</summary>
	Full = 1,
}
