// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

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
	private readonly TimeSpan _first;
	private readonly TimeSpan _greatest;
	private readonly int? _attempts;
	private readonly Random _jitter;
	private readonly Lock _gate = new();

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
	public SshBackoffReconnectPolicy(SshReconnectOptions options, Random? jitter = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		_first = options.FirstDelay;
		_greatest = options.MaximumDelay;
		_attempts = options.MaximumAttempts;
		_jitter = jitter ?? Random.Shared;
	}

	/// <inheritdoc/>
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The random part only keeps attempts apart.")]
	public TimeSpan? GetDelay(SshReconnectAttempt attempt)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		ArgumentOutOfRangeException.ThrowIfLessThan(attempt.Number, 1, nameof(attempt));

		if (attempt.Number > _attempts)
		{
			return null;
		}

		// In ticks as a double, which grows past any delay without overflowing.
		double ticks = Math.Min(_first.Ticks * Math.Pow(2, attempt.Number - 1), _greatest.Ticks);
		double share;

		lock (_gate)
		{
			share = _jitter.NextDouble();
		}

		// The random part is taken off, up to half, so that delays at the greatest one are spread too.
		return TimeSpan.FromTicks((long)(ticks * (1 - (share / 2))));
	}
}
