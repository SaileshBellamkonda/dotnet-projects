// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the endpoint model is experimental

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// A small connection guard that keeps the contract and that a <see cref="ConnectionGuardFault"/> can break: it limits the attempts for a device, locks a device out after refusals by the device, and lets one attempt
/// for a device be in flight at a time.
/// </summary>
/// <remarks>
/// <para>
/// It exists so that the contract suite has a guard to run against in the tests of the core. Its state is kept for each device and credential (the identity of the device and the fingerprint of the credentials): a count of
/// the attempts it allowed (a rate limit, refused as <see cref="ConnectionRefusal.Busy"/>), a count of the refusals by the device that followed one another (a lockout, refused as
/// <see cref="ConnectionRefusal.LockedOut"/>), and what it holds for the attempt in flight (one reservation, given back when it is told how the attempt ended).
/// </para>
/// </remarks>
internal sealed class ReferenceConnectionGuard : IConnectionGuard
{
	/// <summary>The reason code of a refusal because the attempts are used up.</summary>
	internal const string RATE_CODE = "rate.exhausted";

	/// <summary>The reason code of a refusal because the device refused the credentials too often.</summary>
	internal const string LOCKOUT_CODE = "lockout.protect";

	/// <summary>The reason code of a refusal because an attempt for the device is in flight.</summary>
	internal const string IN_FLIGHT_CODE = "device.in-flight";

	/// <summary>The most attempts that the rate limited guard allows for a device.</summary>
	internal const int BUDGET = 12;

	/// <summary>How many refusals by the device in a row the lockout guard tolerates.</summary>
	internal const int LOCKOUT_THRESHOLD = 2;

	private readonly Lock _gate = new();

	private readonly Dictionary<string, DeviceState> _devices = new(StringComparer.Ordinal);

	private readonly ConnectionGuardFault _fault;

	private readonly int _budget;

	private readonly int _lockoutThreshold;

	private ReferenceConnectionGuard(ConnectionGuardFault fault, int budget, int lockoutThreshold)
	{
		_fault = fault;
		_budget = budget;
		_lockoutThreshold = lockoutThreshold;
	}

	/// <summary>Creates the guard that limits the attempts for a device and refuses the rest as busy.</summary>
	/// <param name="fault">The fault to give it, or <see cref="ConnectionGuardFault.None"/>.</param>
	/// <returns>The guard.</returns>
	internal static ReferenceConnectionGuard RateLimited(ConnectionGuardFault fault = ConnectionGuardFault.None) => new(fault, BUDGET, int.MaxValue);

	/// <summary>Creates the guard that locks a device out after refusals by the device and refuses it as locked out.</summary>
	/// <param name="fault">The fault to give it, or <see cref="ConnectionGuardFault.None"/>.</param>
	/// <returns>The guard.</returns>
	internal static ReferenceConnectionGuard LockingOut(ConnectionGuardFault fault = ConnectionGuardFault.None) => new(fault, int.MaxValue, LOCKOUT_THRESHOLD);

	/// <inheritdoc/>
	public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(attempt);

		switch (_fault)
		{
			case ConnectionGuardFault.ThrowsOnEvaluate:
				throw new InvalidOperationException("The reference guard was made to fail.");
			case ConnectionGuardFault.AnswersNothing:
				return default;
			case ConnectionGuardFault.AlwaysRefuses:
				return ValueTask.FromResult(ConnectionGuardDecision.Deny("guard.always-refuses"));
			case ConnectionGuardFault.RefusesRepeatedAttempts when attempt.Number > 1:
				return ValueTask.FromResult(ConnectionGuardDecision.Deny("guard.repeat"));
			case ConnectionGuardFault.RefusesAnEndpoint when attempt.Purpose == ConnectionPurpose.Endpoint:
				return ValueTask.FromResult(ConnectionGuardDecision.Deny("guard.endpoint"));
			case ConnectionGuardFault.RefusesTheFileChannel when attempt.Purpose == ConnectionPurpose.FileChannel:
				return ValueTask.FromResult(ConnectionGuardDecision.Deny("guard.file-channel"));
			case ConnectionGuardFault.ThrowsForTheFileChannel when attempt.Purpose == ConnectionPurpose.FileChannel:
				throw new InvalidOperationException("The reference guard was made to fail for the file channel.");
			default:
				break;
		}

		lock (_gate)
		{
			DeviceState state = StateOf(attempt);
			if (_fault != ConnectionGuardFault.NeverRefuses && RefusalFor(state) is { } refusal)
			{
				return Refuse(refusal);
			}

			state.Used++;
			state.InFlight++;
		}

		return ValueTask.FromResult(ConnectionGuardDecision.Allow());
	}

	/// <inheritdoc/>
	public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		ArgumentNullException.ThrowIfNull(outcome);

		if (_fault == ConnectionGuardFault.ThrowsOnObserve
			|| (_fault == ConnectionGuardFault.ThrowsOnObservingNotAttempted && outcome.Result == ConnectionAttemptResult.NotAttempted))
		{
			throw new InvalidOperationException("The reference guard was made to fail while it learned.");
		}

		bool keepsTheReservation =
			(_fault == ConnectionGuardFault.KeepsTheReservationAfterNotAttempted && outcome.Result == ConnectionAttemptResult.NotAttempted)
			|| (_fault == ConnectionGuardFault.KeepsTheReservationAfterCancellation && outcome.Result == ConnectionAttemptResult.Cancelled);

		lock (_gate)
		{
			DeviceState state = StateOf(attempt);
			if (!keepsTheReservation && state.InFlight > 0)
			{
				state.InFlight--;
			}

			switch (outcome.Result)
			{
				case ConnectionAttemptResult.Connected:
					state.Refusals = 0;
					if (_fault == ConnectionGuardFault.RemembersOnlyTheLastDevice)
					{
						ForgetOtherDevices(attempt);
					}

					break;
				case ConnectionAttemptResult.Failed when outcome.IsDeviceRefusal:
					state.Refusals++;
					break;
				case ConnectionAttemptResult.NotAttempted:
					state.Used--;
					break;
				default:
					break;
			}
		}

		return ValueTask.CompletedTask;
	}

	// The key of the state of a device and credential, or one key for all of them when the guard has the fault that shares it.
	private string KeyOf(ConnectionAttempt attempt) => _fault == ConnectionGuardFault.SharesOneStateAcrossDevices ? "*" : $"{attempt.Operation.Identity}|{attempt.CredentialFingerprint}|{ProtocolOf(attempt)}";

	// A lockout is of the credentials, so it holds for every protocol; the other limits are of one protocol.
	private string? ProtocolOf(ConnectionAttempt attempt) =>
		_lockoutThreshold != int.MaxValue || _fault == ConnectionGuardFault.SharesOneStateAcrossProtocols ? null : attempt.Protocol;

	// The fault that remembers only the device that connected last: the state of every other device is dropped. The caller holds the lock.
	private void ForgetOtherDevices(ConnectionAttempt attempt)
	{
		string own = KeyOf(attempt);
		foreach (string key in _devices.Keys.Where(candidate => !string.Equals(candidate, own, StringComparison.Ordinal)).ToArray())
		{
			_ = _devices.Remove(key);
		}
	}

	// The state of a device and credential.
	private DeviceState StateOf(ConnectionAttempt attempt)
	{
		string key = KeyOf(attempt);
		if (!_devices.TryGetValue(key, out DeviceState? state))
		{
			state = new DeviceState();
			_devices[key] = state;
		}

		return state;
	}

	// The refusal that the state calls for, in the order of the limits: a lockout, the used up attempts, an attempt in flight.
	private (string Code, ConnectionRefusal Kind)? RefusalFor(DeviceState state)
	{
		if (state.Refusals >= _lockoutThreshold)
		{
			return (LOCKOUT_CODE, ConnectionRefusal.LockedOut);
		}

		if (state.Used >= _budget)
		{
			return (RATE_CODE, ConnectionRefusal.Busy);
		}

		return state.InFlight >= 1 ? (IN_FLIGHT_CODE, ConnectionRefusal.Busy) : null;
	}

	// The answer for a refusal, as the fault changes it: a code of an allowance, the other kind, or an exception.
	private ValueTask<ConnectionGuardDecision> Refuse((string Code, ConnectionRefusal Kind) refusal)
	{
		switch (_fault)
		{
			case ConnectionGuardFault.RefusesByThrowing:
				throw new DeviceBusyException("The reference guard refused by throwing.");
			case ConnectionGuardFault.RefusesWithTheCodeOfAnAllowance:
				return ValueTask.FromResult(new ConnectionGuardDecision { Allowed = false, Refusal = refusal.Kind });
			case ConnectionGuardFault.RefusesWithTheWrongKind:
				return ValueTask.FromResult(ConnectionGuardDecision.Deny(refusal.Code, refusal.Kind == ConnectionRefusal.Busy ? ConnectionRefusal.LockedOut : ConnectionRefusal.Busy));
			default:
				return ValueTask.FromResult(ConnectionGuardDecision.Deny(refusal.Code, refusal.Kind));
		}
	}

	private sealed class DeviceState
	{
		internal int Used { get; set; }

		internal int InFlight { get; set; }

		internal int Refusals { get; set; }
	}
}
