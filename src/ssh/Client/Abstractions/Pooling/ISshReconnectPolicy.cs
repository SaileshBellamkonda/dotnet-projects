// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// Decides when a lost connection is made again.
/// </summary>
/// <remarks>
/// <para>
/// It is asked only while <see cref="SshReconnectOptions.Enabled"/> is set, and never after a refused host key or a
/// failed authentication, which end the attempts. The built-in policy doubles the delay from the first to the greatest
/// one and spreads it by a random part. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshReconnectPolicy
{
	/// <summary>Gives the time to wait before an attempt.</summary>
	/// <param name="attempt">Which attempt is next and what went wrong before it.</param>
	/// <returns>
	/// The delay, or <see langword="null"/> to give up. A pool waits at least 100 milliseconds for a policy of the
	/// application.
	/// </returns>
	TimeSpan? GetDelay(SshReconnectAttempt attempt);
}
