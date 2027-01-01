// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Concurrency;

/// <summary>
/// Settings of a <see cref="TaskScope"/>.
/// </summary>
public sealed record TaskScopeOptions
{
	/// <summary>
	/// Gets the time the scope may take, measured from the call to <c>RunAsync</c>.
	/// </summary>
	/// <value>The time, or <see langword="null"/>, the default, for no limit.</value>
	public TimeSpan? Deadline { get; init; }

	/// <summary>
	/// Gets the clock that measures the deadline.
	/// </summary>
	/// <value>The clock; <see cref="TimeProvider.System"/> by default.</value>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;
}
