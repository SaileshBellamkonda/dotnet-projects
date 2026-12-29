// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// How serious an alert is.
/// </summary>
/// <remarks>
/// The values rise with the severity, so two severities can be compared.
/// </remarks>
public enum AlertSeverity
{
	/// <summary>The least serious.</summary>
	Low = 0,

	/// <summary>Between low and high.</summary>
	Medium = 1,

	/// <summary>Serious.</summary>
	High = 2,

	/// <summary>The most serious.</summary>
	Critical = 3
}
