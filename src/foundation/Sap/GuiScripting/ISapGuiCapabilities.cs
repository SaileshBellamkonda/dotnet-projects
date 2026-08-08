// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Reports which optional SAP GUI features the attached release offers.
/// </summary>
/// <remarks>
/// <para>
/// Consumers check a capability instead of comparing versions, so version knowledge stays inside the library. The values are derived from the attached release; every release
/// in the validated range 8.00 through 8.10 currently reports all features as available.
/// </para>
/// </remarks>
/// <seealso cref="ISapGuiApplication.Capabilities"/>
public interface ISapGuiCapabilities
{
	/// <summary>
	/// Gets a value indicating whether table controls are available.
	/// </summary>
	/// <value><see langword="true"/> when <see cref="ISapGuiTableControl"/> is supported; otherwise, <see langword="false"/>.</value>
	bool SupportsTableControl { get; }

	/// <summary>
	/// Gets a value indicating whether tree controls are available.
	/// </summary>
	/// <value><see langword="true"/> when <see cref="ISapGuiTree"/> is supported; otherwise, <see langword="false"/>.</value>
	bool SupportsTreeControl { get; }

	/// <summary>
	/// Gets a value indicating whether toolbar controls are available.
	/// </summary>
	/// <value><see langword="true"/> when <see cref="ISapGuiToolbarControl"/> is supported; otherwise, <see langword="false"/>.</value>
	bool SupportsToolbarControl { get; }
}
