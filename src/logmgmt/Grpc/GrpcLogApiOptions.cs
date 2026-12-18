// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// The bounds, the timestamp window and the anonymous-caller setting of <see cref="GrpcLogApi"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every bound is a policy of the service and not the width of a column: the log store keeps the message and the exception as <c>TEXT</c> and the properties as an <c>HSTORE</c>. A text longer
/// than its bound is cut and ends with the single character <c>…</c>; a structure that is too large (too many properties, a key that is too long) is refused, because a cut key would collide
/// with another key.
/// </para>
/// <para>
/// The timestamp window repeats the partitions that the PostgreSQL repository ensures before it writes (the month before the current month and the three months after it, see the schema script of the
/// <c>logging</c> schema). An entry outside the window cannot be stored, and one such entry would fail the whole chunk it is written with, so the service refuses it on its own. A store without
/// partitions sets a month count to <see langword="null"/> and that side of the check is off.
/// </para>
/// <para>
/// With the PostgreSQL store, a window wider than the partitions it creates lets through an entry that has no partition, and the whole batch written with it fails.
/// </para>
/// <para>
/// Bind the options from the <see cref="SECTION_NAME"/> section of the configuration, or configure them in code.
/// </para>
/// </remarks>
public sealed class GrpcLogApiOptions
{
	/// <summary>The name of the configuration section the options are bound from.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	public const string SECTION_NAME = "LogMgmt:Grpc";

	private int _anonymousWarningLogged;

	/// <summary>Gets or sets the most characters of a message that are stored.</summary>
	/// <value>A number of characters greater than zero; 32768 by default.</value>
	public int MaximumMessageLength { get; set; } = 32768;

	/// <summary>Gets or sets the most characters of an exception text that are stored.</summary>
	/// <value>A number of characters greater than zero; 65536 by default.</value>
	public int MaximumExceptionLength { get; set; } = 65536;

	/// <summary>Gets or sets the most properties an entry may carry.</summary>
	/// <value>A count greater than zero; 64 by default. An entry with more properties is refused.</value>
	public int MaximumPropertyCount { get; set; } = 64;

	/// <summary>Gets or sets the most characters of a property key.</summary>
	/// <value>A number of characters greater than zero; 128 by default. An entry with a longer key is refused.</value>
	public int MaximumPropertyKeyLength { get; set; } = 128;

	/// <summary>Gets or sets the most characters of a property value that are stored.</summary>
	/// <value>A number of characters greater than zero; 4096 by default.</value>
	public int MaximumPropertyValueLength { get; set; } = 4096;

	/// <summary>Gets or sets how many months before the current UTC month an entry may be dated.</summary>
	/// <value>A count of zero or more; 1 by default, as the partitions that the PostgreSQL repository ensures. <see langword="null"/> switches the check of this side off for a store without partitions.</value>
	public int? TimestampMonthsBack { get; set; } = 1;

	/// <summary>Gets or sets how many months after the current UTC month an entry may be dated.</summary>
	/// <value>A count of zero or more; 3 by default, as the partitions that the PostgreSQL repository ensures. <see langword="null"/> switches the check of this side off for a store without partitions.</value>
	public int? TimestampMonthsAhead { get; set; } = 3;

	/// <summary>Gets or sets whether a host accepts calls that carry no identity without a warning.</summary>
	/// <value>
	/// <see langword="false"/> by default: the first call that carries no identity (no <c>LogCallAuthorizationInterceptor</c> in the pipeline) is logged once as a warning. Set it to
	/// <see langword="true"/> for a host on a trusted network that does not authorize callers. A host with a registered <see cref="ILogCallAuthorizer"/> refuses such a call whatever this says.
	/// </value>
	public bool AllowAnonymous { get; set; }

	/// <summary>Marks the warning about anonymous calls as logged.</summary>
	/// <returns><see langword="true"/> for the first caller that asks, so that the warning is written once for the options; <see langword="false"/> afterwards.</returns>
	internal bool TryMarkAnonymousWarningLogged() => Interlocked.Exchange(ref _anonymousWarningLogged, 1) == 0;

	/// <summary>Checks that every bound and every month count is in range.</summary>
	/// <exception cref="ArgumentOutOfRangeException">A bound is zero or negative, or a month count is negative.</exception>
	internal void Validate()
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumMessageLength, nameof(MaximumMessageLength));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumExceptionLength, nameof(MaximumExceptionLength));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumPropertyCount, nameof(MaximumPropertyCount));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumPropertyKeyLength, nameof(MaximumPropertyKeyLength));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumPropertyValueLength, nameof(MaximumPropertyValueLength));
		if (TimestampMonthsBack is < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(TimestampMonthsBack), TimestampMonthsBack, "The month count must not be negative.");
		}

		if (TimestampMonthsAhead is < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(TimestampMonthsAhead), TimestampMonthsAhead, "The month count must not be negative.");
		}
	}
}
