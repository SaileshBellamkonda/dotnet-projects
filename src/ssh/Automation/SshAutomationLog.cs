// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Automation;

/// <summary>The log messages of automation, which hold no output, no answer and no pattern.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshAutomationLog
{
	[LocalizedLoggerMessage(18390, LogLevel.Debug, "Step {Index} sends its answer. Hidden answer: {Hidden}.")]
	public static partial void Sending(ILogger? logger, int index, bool hidden);

	[LocalizedLoggerMessage(18391, LogLevel.Debug, "Step {Index} of a script failed: {Failure}.")]
	public static partial void Failed(ILogger? logger, int index, SshAutomationFailure failure);
}
