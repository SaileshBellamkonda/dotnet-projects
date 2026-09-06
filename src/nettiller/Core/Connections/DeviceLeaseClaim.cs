// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// What a lease coordinator asks of an <see cref="IDeviceLeaseStore"/>: how many of the management sessions of one device it wants, how many the device allows in all, and how long a grant lasts without a renewal.
/// </summary>
/// <remarks>
/// <para>
/// A claim holds what a store needs to decide and nothing of the wait or the failure policy, which belong to the coordinator. <see cref="Key"/> is canonical: the coordinator trims it and folds it to upper case before it
/// builds the claim, so devices whose keys differ only in case share their slots, and a store compares keys ordinally. Instances are immutable; build one with an object initializer. <see cref="Validate"/> reports
/// every problem at once.
/// </para>
/// </remarks>
public sealed record DeviceLeaseClaim
{
	private const int MAX_KEY_LENGTH = 512;

	/// <summary>Gets the canonical key of the device.</summary>
	/// <value>A non-empty key of at most 512 characters, compared ordinally.</value>
	public required string Key { get; init; }

	/// <summary>Gets how many slots the caller wants at the same time.</summary>
	/// <value>At least 1; 1 by default. The slots are granted together or not at all.</value>
	public int Slots { get; init; } = 1;

	/// <summary>Gets how many sessions the device may have in all.</summary>
	/// <value>At least 1. While a grant of the key is held, the capacity of the claim that was granted first stays; a claim that finds the key free fixes the capacity.</value>
	public required int Capacity { get; init; }

	/// <summary>Gets how long a grant lasts without a renewal.</summary>
	/// <value>A positive duration. A store may grant a shorter one.</value>
	public required TimeSpan Ttl { get; init; }

	/// <summary>Finds every problem with the claim.</summary>
	/// <returns>One short fixed message per problem, naming the member and never its value; empty when the claim is valid.</returns>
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

		if (Ttl <= TimeSpan.Zero)
		{
			problems.Add($"{nameof(Ttl)}: must be positive.");
		}

		return problems;
	}
}
