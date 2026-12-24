// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Management.Archive;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Checks an archived configuration against a rule pack.
/// </summary>
public static class ComplianceEvaluator
{
	/// <summary>Gives the result of every rule of a pack for one configuration. It reads its arguments only, so the same inputs give the same results.</summary>
	/// <param name="entry">The archived configuration, redacted and normalized.</param>
	/// <param name="deviceFacts">What is known about the device.</param>
	/// <param name="pack">The rules.</param>
	/// <returns>One result for each rule. A rule that cannot be decided gives <see cref="ComplianceOutcome.Error"/> and never a pass.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static ComplianceDeviceReport Evaluate(ConfigArchiveEntry entry, ComplianceDeviceFacts deviceFacts, ComplianceRulePack pack) => throw new NotImplementedException();
}
