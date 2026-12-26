// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authority;

/// <summary>An authority that holds something of the system which takes time to close.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal interface ISshAuthorityRelease
{
	/// <summary>Disposes of the authority and waits until what it holds is closed.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	ValueTask ReleaseAsync();
}
