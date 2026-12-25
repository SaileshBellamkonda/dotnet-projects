// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Client.Features;

/// <summary>
/// The seams of pooling, reconnecting and keepalives.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshPoolFeatureSeams
{
	/// <summary>What decides which connections are used again, exclusive.</summary>
	public const string POOL_POLICY = "pool-policy";

	/// <summary>What decides when a lost connection is made again, exclusive.</summary>
	public const string RECONNECT_POLICY = "reconnect-policy";

	/// <summary>The settings of the pool.</summary>
	public const string POOL_OPTIONS = "pool-options";

	/// <summary>The settings of reconnecting.</summary>
	public const string RECONNECT_OPTIONS = "reconnect-options";

	/// <summary>The settings of keepalives.</summary>
	public const string KEEPALIVE_OPTIONS = "keepalive-options";
}
