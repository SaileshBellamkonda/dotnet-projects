// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Patch.Internal;

/// <summary>
/// The work one application or comparison may still do: a unit for each node copied, compared or moved.
/// </summary>
internal sealed class WorkBudget(int maxWork)
{
	private long _left = maxWork;

	/// <summary>
	/// Takes units, before the work they stand for is done.
	/// </summary>
	internal void Charge(int units)
	{
		_left -= units;
		if (_left < 0)
		{
			throw new JsonPatchException($"The patch needs more than {maxWork} units of work.");
		}
	}
}
