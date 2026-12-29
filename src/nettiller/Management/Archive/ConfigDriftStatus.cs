// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// What a comparison of a device configuration with its baseline found.
/// </summary>
public enum ConfigDriftStatus
{
	/// <summary>The configuration equals the baseline.</summary>
	NoChange = 0,

	/// <summary>The redacted text differs from the baseline.</summary>
	Changed = 1,

	/// <summary>The redacted text equals the one of the previous version and the hash does not: only a value that redaction masks has changed.</summary>
	SecretOnlyChange = 2,

	/// <summary>There is nothing to compare: no captured version, no earlier version or no intended configuration.</summary>
	NoBaseline = 3,

	/// <summary>The two texts differ by too much to compare them line by line, so there are counts and no hunks.</summary>
	TooLarge = 4,

	/// <summary>
	/// There is an intended configuration and it cannot be compared: the device type has no built-in redaction rule and no pattern, so the intended text cannot be
	/// masked, or nothing of the intended text is left after normalizing.
	/// </summary>
	NotComparable = 5,
}
