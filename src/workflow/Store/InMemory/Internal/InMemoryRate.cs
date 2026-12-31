// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// How far one key of a rated limit has used up its rate.
/// </summary>
internal sealed class InMemoryRate
{
	/// <summary>
	/// Gets or sets the theoretical time of the next start: each start moves it one interval on, and a step may start
	/// at most the burst allowance before it.
	/// </summary>
	internal DateTime NextTokenAt { get; set; }

	/// <summary>
	/// Gets or sets when a step that waits for this rate can reserve its start, or <see langword="null"/> when none does.
	/// </summary>
	internal DateTime? WakeAt { get; set; }
}
