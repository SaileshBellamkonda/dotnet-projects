// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Features;

/// <summary>
/// The version of the contracts a package is built on.
/// </summary>
/// <remarks>
/// <para>
/// A package states the version it was built for in its verbs, as a literal or a constant of its own, never as
/// <see cref="Current"/>, which would always match.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshContract
{
	/// <summary>Gets the version of the loaded contracts.</summary>
	/// <value>1. It rises only with a breaking change of the public surface.</value>
	public static int Current { get; } = 1;
}
