// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The platform families that have their own volatile-line patterns in <see cref="ConfigNormalizer"/>, as flags: the form the built-in patterns are written in.
/// </summary>
/// <remarks>The public name of a family is <see cref="ConfigFamilyId"/>, which maps to these flags; a family the library does not know maps to <see cref="None"/>.</remarks>
[Flags]
internal enum ConfigFamily
{
	/// <summary>No family: only the patterns common to every platform apply.</summary>
	None = 0,

	/// <summary>Every family (an unknown device type applies all patterns).</summary>
	All = None,
}
