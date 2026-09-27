// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The connection guard of the sample: it stops asking a device that has refused the same credentials <see cref="MAX_REFUSALS"/> times in a row, so that a wrong password is not tried again and again until the account is locked.
/// </summary>
/// <remarks>
/// <para>
/// A guard decides before every attempt to connect (<see cref="IConnectionGuard.EvaluateAsync"/>) and learns how the attempt ended (<see cref="IConnectionGuard.ObserveAsync"/>). This one counts, for each device and credential
/// domain, the attempts that ended with a refusal of the credentials <b>by the device</b> (<see cref="ConnectionAttemptOutcome.IsDeviceRefusal"/>), for the credentials the attempts used (<see cref="ConnectionAttempt.CredentialFingerprint"/>,
/// which it never logs). A connection that is made clears the count. A failure that is not a refusal of the credentials (a timeout, a secret that could not be read, a refusal by another guard) and an attempt that was cancelled
/// leave it as it is, because none of them says whether the credentials are good. Once the count reaches <see cref="MAX_REFUSALS"/>, the guard refuses further attempts with the reason code <see cref="LOCKED_OUT_CODE"/> and
/// <see cref="ConnectionRefusal.LockedOut"/>: the client raises a <see cref="DeviceAuthenticationException"/> whose failure kind is <see cref="NetTillerFailureKind.LockoutGuard"/>, with fixed text, and no connection is opened.
/// </para>
/// <para>
/// <b>How the lock ends.</b> The guard keeps no clock, so that it is deterministic and a test needs no waiting: the lock holds for the credentials that were refused, and ends only when the host calls <see cref="Reset"/>.
/// Other credentials are not locked (a rotated password is another fingerprint and starts a new count), but the entry of the refused ones stays until <see cref="Reset"/>. A guard for production adds a cooldown, driven by a <see cref="TimeProvider"/>.
/// </para>
/// <para>
/// <b>State.</b> The guard is a singleton shared by every credential domain and every caller, so the table is guarded by a lock. An entry is a device, as a credential domain sees it, with the credentials that were refused, and it
/// is removed by a connection with those credentials. The table does not grow beyond <see cref="MAX_TRACKED_ENTRIES"/> entries: past that number a refusal is not counted, which is the guard failing open rather than growing without
/// limit. The calls never block and never wait for anything.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class LoopbackConnectionGuard : IConnectionGuard
{
	/// <summary>The number of refusals in a row, by the device and for the same credentials, after which the guard refuses further attempts.</summary>
	public const int MAX_REFUSALS = 3;

	/// <summary>The reason code of a refusal: <c>sample.too-many-refusals</c>. It is all that a refusal tells the caller.</summary>
	public const string LOCKED_OUT_CODE = "sample.too-many-refusals";

	/// <summary>The number of entries the guard keeps at once, one for each device and credentials that were refused: a refusal past this number is not counted until a connection or <see cref="Reset"/> frees a place.</summary>
	public const int MAX_TRACKED_ENTRIES = 1024;

	private readonly Lock _sync = new();

	private readonly Dictionary<AttemptKey, int> _refusals = [];

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="attempt"/> is <see langword="null"/>.</exception>
	public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(attempt);

		bool lockedOut;
		lock (_sync)
		{
			lockedOut = _refusals.TryGetValue(KeyOf(attempt), out int refusals) && refusals >= MAX_REFUSALS;
		}

		return ValueTask.FromResult(lockedOut ? ConnectionGuardDecision.Deny(LOCKED_OUT_CODE, ConnectionRefusal.LockedOut) : ConnectionGuardDecision.Allow());
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="attempt"/> or <paramref name="outcome"/> is <see langword="null"/>.</exception>
	public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		ArgumentNullException.ThrowIfNull(outcome);

		AttemptKey key = KeyOf(attempt);
		lock (_sync)
		{
			if (outcome.Result == ConnectionAttemptResult.Connected)
			{
				_ = _refusals.Remove(key);
			}
			else if (outcome.Result == ConnectionAttemptResult.Failed && outcome.IsDeviceRefusal)
			{
				if (_refusals.TryGetValue(key, out int refusals))
				{
					_refusals[key] = Math.Min(refusals + 1, MAX_REFUSALS);
				}
				else if (_refusals.Count < MAX_TRACKED_ENTRIES)
				{
					_refusals[key] = 1;
				}
			}
		}

		return ValueTask.CompletedTask;
	}

	/// <summary>Forgets the refusals of a device, so that the next attempt is allowed.</summary>
	/// <param name="identity">The identity of the device: its device key when the target has one, otherwise <c>host:port</c> (<see cref="PolicyContext.Identity"/>).</param>
	/// <param name="credentialDomain">The credential domain of the client that counted, or <see langword="null"/> for the default domain.</param>
	/// <exception cref="ArgumentNullException"><paramref name="identity"/> is <see langword="null"/>.</exception>
	public void Reset(string identity, string? credentialDomain = null)
	{
		ArgumentNullException.ThrowIfNull(identity);

		lock (_sync)
		{
			AttemptKey[] keys = [.. _refusals.Keys.Where(key => string.Equals(key.Identity, identity, StringComparison.Ordinal) && string.Equals(key.Domain, credentialDomain, StringComparison.Ordinal))];
			foreach (AttemptKey key in keys)
			{
				_ = _refusals.Remove(key);
			}
		}
	}

	private static AttemptKey KeyOf(ConnectionAttempt attempt) => new(attempt.Operation.CredentialDomain, attempt.Operation.Identity, attempt.CredentialFingerprint);

	/// <summary>What the guard counts for: a device, as a credential domain sees it, and the credentials that were used.</summary>
	/// <param name="Domain">The credential domain of the client, <see langword="null"/> for the default domain.</param>
	/// <param name="Identity">The identity of the device.</param>
	/// <param name="Fingerprint">The fingerprint of the credentials.</param>
	private readonly record struct AttemptKey(string? Domain, string Identity, string Fingerprint);
}
