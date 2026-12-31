// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode;

/// <summary>
/// Tests of <see cref="LodeDiagnosticSeverity"/>.
/// </summary>
/// <remarks>
/// <para>
/// The expected members come from the diagnostic shape of the Lode specification internals.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LodeDiagnosticSeverityTests
{
	/// <summary>The severities are information, warning and error, from the least to the most serious.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-001")]
	public void LodeDiagnosticSeverity_ShouldListTheSeveritiesFromLeastToMostSerious()
	{
		// Act
		LodeDiagnosticSeverity[] severities = Enum.GetValues<LodeDiagnosticSeverity>();

		// Assert
		Assert.Equal([LodeDiagnosticSeverity.Info, LodeDiagnosticSeverity.Warning, LodeDiagnosticSeverity.Error], severities);
	}
}
