// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// What a stream does with an event that arrives while its buffer is full.
/// </summary>
[Experimental("GBNP0004", Message = "Operation streams are experimental and may change in a minor release.")]
public enum DeviceStreamOverflowPolicy
{
	/// <summary>The stream fails with the output-limit failure, so that no event is lost without the consumer knowing it.</summary>
	Fail = 0,

	/// <summary>The oldest event of the buffer is dropped and counted.</summary>
	DropOldest = 1,
}
