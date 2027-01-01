// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// How one stream buffers its events and how long it waits for them.
/// </summary>
[Experimental("GBNP0004", Message = "Operation streams are experimental and may change in a minor release.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record DeviceStreamOptions
{
	/// <summary>The largest buffer a stream may be given.</summary>
	public const int MAX_CAPACITY = 65_536;

	/// <summary>Gets the number of events the stream holds for a consumer that has not read them.</summary>
	/// <value>256 by default; at least 1 and at most <see cref="MAX_CAPACITY"/>.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is outside those bounds.</exception>
	public int Capacity
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(Capacity));
			ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MAX_CAPACITY, nameof(Capacity));
			field = value;
		}
	} = 256;

	/// <summary>Gets what happens to an event that arrives while the buffer is full.</summary>
	/// <value><see cref="DeviceStreamOverflowPolicy.Fail"/> by default.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a defined policy.</exception>
	public DeviceStreamOverflowPolicy OverflowPolicy
	{
		get;
		init
		{
			if (!Enum.IsDefined(value))
			{
				throw new ArgumentOutOfRangeException(nameof(OverflowPolicy), value, "The overflow policy is not a defined value.");
			}

			field = value;
		}
	}

	/// <summary>Gets how long the stream may go without an event before it fails with <see cref="DeviceReadTimeoutException"/>.</summary>
	/// <value><see langword="null"/> (the default) for no limit; otherwise more than zero and at most <see cref="int.MaxValue"/> milliseconds.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is outside those bounds.</exception>
	public TimeSpan? IdleTimeout
	{
		get;
		init
		{
			if (value is { } limit)
			{
				ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(limit, TimeSpan.Zero, nameof(IdleTimeout));
				ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, TimeSpan.FromMilliseconds(int.MaxValue), nameof(IdleTimeout));
			}

			field = value;
		}
	}
}
