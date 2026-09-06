// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// What the device keeps of the lines that came before a rejected configuration line, once the engine has cleaned up.
/// </summary>
/// <remarks>
/// The engine derives <see cref="DeviceConfigException.RetainedLineCount"/> from this value and from the candidate model instead of from what a driver remembers, so a caller that undoes a failed send
/// knows how many lines the device still holds.
/// </remarks>
public enum RejectModel
{
	/// <summary>The lines accepted before the rejection stay: they are live (an immediate platform) or pending in a candidate that survives the cleanup (a shared candidate).</summary>
	KeepsAccepted = 0,

	/// <summary>The cleanup discards all of them: the candidate is private to the session or is discarded explicitly, so the device holds none of the lines.</summary>
	DiscardsAll = 1,

	/// <summary>Lines inside a block that is still open are discarded and lines of blocks that were closed stay (FortiOS <c>config</c> / <c>end</c> blocks and their <c>abort</c>).</summary>
	BlockAware = 2,
}
