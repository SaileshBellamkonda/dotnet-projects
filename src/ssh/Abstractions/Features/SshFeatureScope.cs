// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Features;

/// <summary>
/// What a feature belongs to.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshFeatureScope
{
	/// <summary>The client or server of the builder the verb was called on.</summary>
	Builder = 0,

	/// <summary>Every client and server of the container.</summary>
	Container = 1,
}
