// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// What a caller asks of an <see cref="IDeviceLeaseCoordinator"/>: how many of the management sessions of one device it needs, and how long it may wait for them.
/// </summary>
/// <remarks>
/// <para>
/// The device is identified by <see cref="Key"/>: the <see cref="DeviceTarget.DeviceKey"/> when the target has one, else the resolved endpoint (<c>host:port</c>). The key is a device identity, so it
/// is never used as a metric tag. Instances are immutable; build one with an object initializer. <see cref="Validate"/> reports every problem at once.
/// </para>
/// </remarks>
public sealed record DeviceLeaseRequest
{
	private const int MAX_KEY_LENGTH = 512;

	/// <summary>The default for <see cref="Ttl"/>.</summary>
	public static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(5);

	/// <summary>The default for <see cref="WaitTimeout"/>.</summary>
	public static readonly TimeSpan DefaultWaitTimeout = TimeSpan.FromSeconds(30);

	/// <summary>Gets the identity of the device the sessions are for.</summary>
	/// <value>A non-empty key of at most 512 characters, compared ignoring case.</value>
	public required string Key { get; init; }

	/// <summary>Gets how many sessions the caller needs at the same time.</summary>
	/// <value>At least 1; 1 by default. A file transfer needs 2 (the shell and the file channel). The slots are granted together or not at all.</value>
	public int Slots { get; init; } = 1;

	/// <summary>Gets how many sessions the device may have in all.</summary>
	/// <value>At least 1. The first caller for a device decides: while sessions are held or awaited for a key, the capacity of the first request stays.</value>
	public required int Capacity { get; init; }

	/// <summary>Gets the longest time to wait for the slots.</summary>
	/// <value><see cref="DefaultWaitTimeout"/> by default; <see cref="Timeout.InfiniteTimeSpan"/> waits without limit, <see cref="TimeSpan.Zero"/> does not wait. Not negative otherwise.</value>
	/// <remarks>A request that cannot be granted in time fails with a <see cref="DeviceBusyException"/>, which is retriable.</remarks>
	public TimeSpan WaitTimeout { get; init; } = DefaultWaitTimeout;

	/// <summary>Gets how long a lease lasts without being renewed.</summary>
	/// <value>A positive duration; <see cref="DefaultTtl"/> by default.</value>
	/// <remarks>Only a coordinator that shares leases between processes through a store (<see cref="IDeviceLeaseStore"/>)
	/// uses it: the store lapses a lease that is not renewed within it, and the coordinator renews the lease at a third of
	/// it while it is held. A lease of the in-process coordinator lasts until it is disposed.</remarks>
	public TimeSpan Ttl { get; init; } = DefaultTtl;

	/// <summary>Gets what to do when a shared system behind the coordinator is unavailable.</summary>
	/// <value><see cref="DeviceLeaseFailurePolicy.FailClosed"/> by default.</value>
	public DeviceLeaseFailurePolicy FailurePolicy { get; init; } = DeviceLeaseFailurePolicy.FailClosed;

	/// <summary>Gets whether the request only asks whether the slots are free right now.</summary>
	/// <value><see langword="false"/> by default. Set by the client for the request it makes before it frees the slots of
	/// an idle pooled session: the request does not wait (<see cref="WaitTimeout"/> is zero), the client handles the
	/// refusal itself, and the health checks do not count the refusal as a busy rejection. A coordinator treats the request
	/// like any other.</value>
	internal bool IsProbe { get; init; }

	/// <summary>Finds every problem with the request.</summary>
	/// <returns>One short fixed message per problem, naming the member and never its value; empty when the request is valid.</returns>
	public IReadOnlyList<string> Validate()
	{
		List<string> problems = [];

		if (string.IsNullOrWhiteSpace(Key))
		{
			problems.Add($"{nameof(Key)}: must not be empty.");
		}
		else if (Key.Length > MAX_KEY_LENGTH)
		{
			problems.Add($"{nameof(Key)}: must be at most {MAX_KEY_LENGTH} characters.");
		}

		if (Slots < 1)
		{
			problems.Add($"{nameof(Slots)}: must be at least 1.");
		}

		if (Capacity < 1)
		{
			problems.Add($"{nameof(Capacity)}: must be at least 1.");
		}

		if (WaitTimeout < TimeSpan.Zero && WaitTimeout != Timeout.InfiniteTimeSpan)
		{
			problems.Add($"{nameof(WaitTimeout)}: must not be negative, except Timeout.InfiniteTimeSpan.");
		}

		if (Ttl <= TimeSpan.Zero)
		{
			problems.Add($"{nameof(Ttl)}: must be positive.");
		}

		if (!Enum.IsDefined(FailurePolicy))
		{
			problems.Add($"{nameof(FailurePolicy)}: must be a defined value.");
		}

		return problems;
	}

	/// <summary>Throws when the request has a problem.</summary>
	/// <exception cref="ArgumentException">Thrown with every problem in the message (fixed text, no value of the request).</exception>
	internal void ThrowIfInvalid()
	{
		IReadOnlyList<string> problems = Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException("The lease request is invalid: " + string.Join(" ", problems), "request");
		}
	}
}
