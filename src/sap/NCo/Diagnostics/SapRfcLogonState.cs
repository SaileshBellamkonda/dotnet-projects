// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo.Diagnostics;

/// <summary>
/// Whether SAP refused the logon of a destination.
/// </summary>
internal sealed class SapRfcLogonState
{
	/// <summary>Gets or sets a value indicating whether SAP refused the logon.</summary>
	/// <value><see langword="true"/> after a refused logon.</value>
	public bool IsRefused { get; set; }
}
