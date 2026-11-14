// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// An extension of another type that holds a key of its own choosing, to stand for a package that put its data under the key of the port-state profile.
/// </summary>
/// <param name="Key">The key the extension reports.</param>
internal sealed record ForeignExtension(string Key) : IPlatformExtension
{
	/// <summary>Reports no problem.</summary>
	/// <param name="path">The path of the extension.</param>
	/// <param name="violations">The list the problems would be added to.</param>
	public void Validate(string path, ICollection<PlatformViolation> violations)
	{
	}
}
