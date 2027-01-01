// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Represents how large a diagnostic report may be.
/// </summary>
public sealed record AggregationLimits
{
	/// <summary>Gets the most groups, and projects without a result, that are listed.</summary>
	/// <value>At least 1; 20 by default.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is below 1.</exception>
	public int MaxGroups
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			field = value;
		}
	} = 20;

	/// <summary>Gets the most locations that are listed per group.</summary>
	/// <value>At least 1; 5 by default.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is below 1.</exception>
	public int MaxLocations
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			field = value;
		}
	} = 5;

	/// <summary>Gets the most characters of a message.</summary>
	/// <value>At least 4; 300 by default.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is below 4.</exception>
	public int MaxMessageLength
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 4);
			field = value;
		}
	} = 300;
}
