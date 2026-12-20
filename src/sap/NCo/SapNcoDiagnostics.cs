// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// The names under which this library reports its traces and metrics.
/// </summary>
public static class SapNcoDiagnostics
{
	/// <summary>The name of the <see cref="ActivitySource"/> of the RFC calls, for <c>AddSource</c>.</summary>
	public const string ActivitySourceName = "GoldBull.Sap.NCo";

	/// <summary>The name of the meter of the RFC calls and connection pools, for <c>AddMeter</c>.</summary>
	public const string MeterName = "GoldBull.Sap.NCo";
}
