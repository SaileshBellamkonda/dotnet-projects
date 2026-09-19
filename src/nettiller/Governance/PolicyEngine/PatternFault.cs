// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// What is wrong with a pattern of a rule.
/// </summary>
internal enum PatternFault
{
	/// <summary>Nothing: the pattern is valid.</summary>
	None = 0,

	/// <summary>The pattern is null, empty or white space.</summary>
	Blank = 1,

	/// <summary>The pattern has more characters than the limit.</summary>
	TooLong = 2,

	/// <summary>The pattern is not a regular expression.</summary>
	Invalid = 3,

	/// <summary>The pattern uses a construct that the linear-time engine cannot run.</summary>
	NotLinearTime = 4,
}
