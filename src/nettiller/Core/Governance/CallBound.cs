// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The time bound that the client of a credential domain puts on one call into code of the host, a session write gate or a connection guard: how long the call has, the clock that measures it, and the logger that reports a call that ran out of time.
/// </summary>
/// <remarks>
/// <para>
/// Made from <see cref="NetTillerOptions.GovernanceCallTimeout"/> by <see cref="Of"/>, which makes none when the option is not set, so the code that asks a gate or a guard has one test to make: no bound, no change. <see cref="AbandonableCalls"/> applies it.
/// </para>
/// </remarks>
internal sealed class CallBound
{
	/// <summary>Initializes a new instance of the <see cref="CallBound"/> class.</summary>
	/// <param name="limit">The time one call has.</param>
	/// <param name="timeProvider">The clock that measures it.</param>
	/// <param name="logger">The logger that reports a call that ran out of time, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="timeProvider"/> is <see langword="null"/>.</exception>
	internal CallBound(TimeSpan limit, TimeProvider timeProvider, ILogger? logger)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);

		Limit = limit;
		TimeProvider = timeProvider;
		Logger = logger ?? NullLogger.Instance;
	}

	/// <summary>Gets the time one call has.</summary>
	/// <value>A time span of at least one millisecond, as <see cref="NetTillerOptionsValidator"/> checked it.</value>
	internal TimeSpan Limit { get; }

	/// <summary>Gets the clock that measures the time.</summary>
	/// <value>The <see cref="TimeProvider"/> of the client.</value>
	internal TimeProvider TimeProvider { get; }

	/// <summary>Gets the logger that reports a call that ran out of time.</summary>
	/// <value>The logger of the client, or a logger that discards everything.</value>
	internal ILogger Logger { get; }

	/// <summary>Makes the bound that an option asks for.</summary>
	/// <param name="limit"><see cref="NetTillerOptions.GovernanceCallTimeout"/>.</param>
	/// <param name="timeProvider">The clock of the client.</param>
	/// <param name="logger">The logger of the client, or <see langword="null"/> for none.</param>
	/// <returns>The bound, or <see langword="null"/> when <paramref name="limit"/> is <see langword="null"/>: no bound.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="timeProvider"/> is <see langword="null"/> and a limit is set.</exception>
	internal static CallBound? Of(TimeSpan? limit, TimeProvider timeProvider, ILogger? logger) => limit is { } time ? new CallBound(time, timeProvider, logger) : null;
}
