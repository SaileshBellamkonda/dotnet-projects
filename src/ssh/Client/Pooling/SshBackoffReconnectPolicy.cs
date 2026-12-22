// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// The built-in reconnect policy: the delay doubles from the first to the greatest one and is spread by a random part.
/// </summary>
/// <remarks>
/// <para>
/// The random part keeps connections that were lost together from being made again at the same moment. A delay is never
/// longer than <see cref="SshReconnectOptions.MaximumDelay"/>, and the policy gives up after
/// <see cref="SshReconnectOptions.MaximumAttempts"/> attempts when that is set.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshBackoffReconnectPolicy : ISshReconnectPolicy
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshBackoffReconnectPolicy"/> class.
	/// </summary>
	/// <param name="options">The delays and the attempt limit.</param>
	/// <param name="jitter">
	/// Gives the random part, which grows with <see cref="Random.NextDouble"/>; <see langword="null"/> for
	/// <see cref="Random.Shared"/>. The policy calls it one thread at a time, so it need not be safe to use from several,
	/// as long as nothing else uses it.
	/// </param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshBackoffReconnectPolicy(SshReconnectOptions options, Random? jitter = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	public TimeSpan? GetDelay(SshReconnectAttempt attempt) => throw new NotImplementedException();
}
