// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// What the capture of a configuration did to the archive.
/// </summary>
/// <remarks>Serialized by name.</remarks>
public enum ComplianceCaptureStatus
{
	/// <summary>The archive took a new version.</summary>
	Added = 0,

	/// <summary>The configuration equals the latest version, so nothing was added.</summary>
	Unchanged = 1,
}
