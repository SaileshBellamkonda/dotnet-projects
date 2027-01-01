// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Specifies how severe a build diagnostic is.
/// </summary>
public enum BuildSeverity
{
	/// <summary>Information only; it is not a finding.</summary>
	Info,

	/// <summary>A warning; it is a finding.</summary>
	Warning,

	/// <summary>An error; it is a finding.</summary>
	Error,
}
