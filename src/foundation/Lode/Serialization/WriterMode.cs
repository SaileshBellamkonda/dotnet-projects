// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization;

/// <summary>
/// How a writer treats the tag of a value in a polymorphic slot.
/// </summary>
public enum WriterMode
{
	/// <summary>The tag is always written.</summary>
	Stable = 0,

	/// <summary>The tag is left out when reading the text without it gives the same type and value.</summary>
	Minimal = 1,
}
