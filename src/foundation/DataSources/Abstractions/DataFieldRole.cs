// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>What a field of a dataset stands for.</summary>
public enum DataFieldRole
{
	/// <summary>A value rows are told apart or grouped by.</summary>
	Dimension = 0,

	/// <summary>A number that can be charted.</summary>
	Measure = 1,

	/// <summary>A point in time on the time axis.</summary>
	Time = 2,
}
