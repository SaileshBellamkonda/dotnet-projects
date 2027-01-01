// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Writing;

/// <summary>
/// The text that a value is written as.
/// </summary>
internal enum CanonicalFormat
{
	/// <summary>Lode with one entry or element per line.</summary>
	Pretty,

	/// <summary>Lode on one line with no spaces.</summary>
	Compact,

	/// <summary>JSON on one line with no spaces.</summary>
	Json,
}
