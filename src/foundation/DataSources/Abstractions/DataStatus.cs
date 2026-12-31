// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>The outcome of a read from a data source.</summary>
public enum DataStatus
{
	/// <summary>The data was read.</summary>
	Ok = 0,

	/// <summary>The user may not read it.</summary>
	Forbidden = 1,

	/// <summary>There is nothing by that name.</summary>
	NotFound = 2,

	/// <summary>The source does not offer it, or cannot be reached.</summary>
	Unavailable = 3,

	/// <summary>The user has to sign in again.</summary>
	SignInRequired = 4,

	/// <summary>The source asks to be called less often.</summary>
	Throttled = 5,

	/// <summary>The read failed.</summary>
	Failed = 6,
}
