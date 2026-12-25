// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Automation;

/// <summary>
/// Why a script failed.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshAutomationFailure
{
	/// <summary>No reason is known.</summary>
	None = 0,

	/// <summary>The expected output did not arrive in time.</summary>
	Timeout = 1,

	/// <summary>More unmatched output arrived than the buffer holds.</summary>
	BufferLimit = 2,

	/// <summary>A pattern took longer to match than its limit.</summary>
	MatchTimeout = 3,

	/// <summary>The channel closed while a step waited.</summary>
	ChannelClosed = 4,

	/// <summary>A prompt that a secret answered was shown again.</summary>
	RepeatedPrompt = 5,
}
