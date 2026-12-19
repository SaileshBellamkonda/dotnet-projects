// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// The names under which the library reports telemetry.
/// </summary>
/// <remarks>
/// <para>
/// Spans cover connecting, logon, transactions, commands and new sessions. Their tags name the system, client, transaction and logon status, never a user, a password or a
/// field value. Subscribe with <c>AddSource(SapGuiDiagnostics.ActivitySourceName)</c> in OpenTelemetry.
/// </para>
/// </remarks>
public static class SapGuiDiagnostics
{
	/// <summary>The name of the <see cref="System.Diagnostics.ActivitySource"/> of the library.</summary>
	public const string ActivitySourceName = "GoldBull.Sap.GuiScripting";
}
