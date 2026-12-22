// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Features;

/// <summary>
/// How much a finding matters.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshFeatureSeverity
{
	/// <summary>Listed and counted; the host starts.</summary>
	Information = 0,

	/// <summary>A mistake in the set-up; the host does not start.</summary>
	Problem = 1,
}
