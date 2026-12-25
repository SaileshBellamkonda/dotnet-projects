// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>
/// How a configuration differs from what it was compared with. The names are those of the drift statuses of the archive
/// package, which a client of the orchestrations need not reference.
/// </summary>
/// <remarks>Serialized by name.</remarks>
public enum ComplianceDriftStatus
{
	/// <summary>The two are equal.</summary>
	NoChange = 0,

	/// <summary>The text differs.</summary>
	Changed = 1,

	/// <summary>Only a value that redaction hides differs.</summary>
	SecretOnlyChange = 2,

	/// <summary>There is nothing to compare with.</summary>
	NoBaseline = 3,

	/// <summary>The difference is too large to compare.</summary>
	TooLarge = 4,

	/// <summary>The intended configuration cannot be compared: it cannot be masked for the device type, or it is empty.</summary>
	NotComparable = 5,
}
