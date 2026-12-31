// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Limits;

/// <summary>
/// A named limit of a task hub: how many of its steps run at once and how fast they start.
/// </summary>
/// <remarks>
/// Both bounds apply to each key of the limit separately, and a definition with neither restricts nothing.
/// <see cref="RatePermits"/> and <see cref="RatePeriod"/> are set together or not at all.
/// </remarks>
public sealed record WorkflowLimitDefinition
{
	/// <summary>Gets the name of the limit, unique in its task hub.</summary>
	/// <value>At most <see cref="WorkflowLimitConstants.MAX_LIMIT_NAME_LENGTH"/> characters, not blank.</value>
	public required string Name { get; init; }

	/// <summary>Gets the most steps of one key that run at once.</summary>
	/// <value>Zero or more, where zero admits none, or <see langword="null"/> for no bound.</value>
	public int? MaxConcurrent { get; init; }

	/// <summary>Gets how many steps of one key may start in each <see cref="RatePeriod"/>.</summary>
	/// <value>One or more, or <see langword="null"/> for no rate.</value>
	public int? RatePermits { get; init; }

	/// <summary>Gets the time that <see cref="RatePermits"/> starts are spread over.</summary>
	/// <value>More than zero, or <see langword="null"/> for no rate.</value>
	public TimeSpan? RatePeriod { get; init; }

	/// <summary>Gets how many steps of one key may start at once before the rate spaces them.</summary>
	/// <value>One or more. Defaults to <c>1</c>. Without a rate it has no effect.</value>
	public int Burst { get; init; } = 1;

	/// <summary>Refuses a definition that a store cannot keep.</summary>
	/// <exception cref="ArgumentException"><see cref="Name"/> is blank or too long, or only one of <see cref="RatePermits"/> and <see cref="RatePeriod"/> is set.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><see cref="MaxConcurrent"/> is negative, <see cref="RatePermits"/> or <see cref="Burst"/> is less than one, or <see cref="RatePeriod"/> is not positive.</exception>
	public void Validate()
	{
		WorkflowLimitConstants.ValidateLimitName(Name, nameof(Name));
		WorkflowLimitConstants.ValidateCap(MaxConcurrent, nameof(MaxConcurrent));
		ArgumentOutOfRangeException.ThrowIfLessThan(Burst, 1, nameof(Burst));
		if (RatePermits.HasValue != RatePeriod.HasValue)
		{
			throw new ArgumentException("A rate needs both its permits and its period.", RatePermits.HasValue ? nameof(RatePeriod) : nameof(RatePermits));
		}

		if (RatePermits is int permits)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(permits, 1, nameof(RatePermits));
		}

		if (RatePeriod is TimeSpan period)
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(period, TimeSpan.Zero, nameof(RatePeriod));
		}
	}
}
