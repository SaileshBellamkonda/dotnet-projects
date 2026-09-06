// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// How well the evidence behind an <see cref="ErrorPattern"/> is known.
/// </summary>
/// <remarks>
/// <para>
/// An error pattern guessed from memory or from another platform either misses the real rejection (a rejected line is taken for an accepted one) or matches ordinary output (an accepted line is
/// taken for a rejected one). Every pattern therefore names where it came from, and a platform that has devices to test against should carry only <see cref="Capture"/> patterns (a review item: nothing enforces it).
/// </para>
/// </remarks>
public enum PatternOrigin
{
	/// <summary>The text was captured from a real device or a lab image of the platform, and <see cref="ErrorPattern.Source"/> names the capture.</summary>
	Capture = 0,

	/// <summary>The text comes from a recorded session of a device that is not available for testing; <see cref="ErrorPattern.Source"/> names the transcript. Unverified against a live device.</summary>
	Transcript = 1,

	/// <summary>The text comes from vendor documentation and was never observed; <see cref="ErrorPattern.Source"/> names the document. Unverified.</summary>
	Documentation = 2,

	/// <summary>The pattern is shared with a related platform and was not observed on this one; <see cref="ErrorPattern.Source"/> names the platform it was taken from. Unverified.</summary>
	Inherited = 3,
}
