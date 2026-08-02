// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.ContainerLab.Runner;

/// <summary>
/// Source-generated log messages of <see cref="ContainerLabHelperContainer"/>'s startup sequence.
/// </summary>
/// <remarks>
/// Kept separate from <see cref="ContainerLabHelperContainer"/> itself only because <c>[LoggerMessage]</c> requires a <see langword="partial"/> method, matching
/// the pattern <c>GoldBull.NetTiller.Workflow.Steps.Internal.NetTillerStepLog</c> already uses in this repository.
/// </remarks>
internal static partial class ContainerLabRunnerLog
{
	/// <summary>Logs that the helper container's <c>/etc/hosts</c> bind mount failed with its known single-file-bind failure shape and startup is retrying without it.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(LogLevel.Warning, "The containerlab helper container's /etc/hosts bind mount failed with the known single-file-bind failure shape (a Rancher Desktop/WSL2 limitation); retrying container creation without it. Inter-node hostname resolution via containerlab's own /etc/hosts entries will not reach the host's file on this setup; nodes remain reachable by IP or published port.")]
	internal static partial void EtcHostsBindMountUnavailable(ILogger logger);

	/// <summary>Logs that a helper container startup attempt failed and either will be retried or has exhausted the configured attempt budget.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exception">The failure.</param>
	/// <param name="attempt">The attempt number that failed, starting at 1.</param>
	/// <param name="maxAttempts">The configured maximum number of attempts.</param>
	[LoggerMessage(LogLevel.Debug, "Containerlab helper container startup attempt {attempt} of {maxAttempts} failed.")]
	internal static partial void HelperContainerStartAttemptFailed(ILogger logger, Exception exception, int attempt, int maxAttempts);
}
