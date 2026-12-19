// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo.Models;

/// <summary>
/// Represents cached SAP system identification and client information for an RFC destination.
/// </summary>
/// <remarks>
/// <para>
/// This record is used internally to cache SAP system metadata (System ID and Client) retrieved from RFC destinations.
/// Once cached, this data remains valid for the lifetime of the application process and is keyed by destination name.
/// </para>
/// </remarks>
internal sealed record SapSystemData
{
	/// <summary>
	/// Gets the SAP System ID (e.g., "PRD", "QAS", "DEV") associated with the RFC destination.
	/// </summary>
	/// <value>
	/// The System ID as a non-empty string.
	/// </value>
	public required string SystemId { get; init; }

	/// <summary>
	/// Gets the SAP Client (e.g., "100", "200") associated with the RFC destination.
	/// </summary>
	/// <value>
	/// The Client ID as a non-empty string.
	/// </value>
	public required string Client { get; init; }
}
