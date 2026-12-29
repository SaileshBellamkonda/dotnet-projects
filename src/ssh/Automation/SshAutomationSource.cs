// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Automation;

/// <summary>
/// Which output of the program a step waits on.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 5.2.
/// </para>
/// </remarks>
public enum SshAutomationSource
{
	/// <summary>The data of the channel, which is all output of a program on a terminal.</summary>
	Output = 0,

	/// <summary>The standard error data of a program without a terminal.</summary>
	StandardError = 1,
}
