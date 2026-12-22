// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// Decides which pooled connections are used again.
/// </summary>
/// <remarks>
/// <para>
/// It is asked only about connections of the identity that is wanted, so it can narrow reuse and never widen it. The
/// built-in policy reuses a connection that has a place free. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshPoolPolicy
{
	/// <summary>Decides whether a connection serves one more caller.</summary>
	/// <param name="connection">The state of the connection.</param>
	/// <returns><see langword="true"/> to use it; otherwise the pool looks further or makes a new one.</returns>
	bool CanReuse(SshPooledConnectionInfo connection);
}
