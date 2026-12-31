// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>Keeps copies of checkpoints outside the database and reads them back.</summary>
/// <remarks>
/// The copies help only where someone who can change the database cannot change them. Publishing a checkpoint twice is
/// allowed.
/// </remarks>
public interface ILogCheckpointPublisher
{
	/// <summary>Publishes one checkpoint.</summary>
	/// <param name="checkpoint">The checkpoint.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the copy is kept.</returns>
	Task PublishAsync(LogCheckpoint checkpoint, CancellationToken cancellationToken = default);

	/// <summary>Reads the published checkpoints.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns every published checkpoint, in the order published.</returns>
	Task<IReadOnlyList<LogCheckpoint>> ReadAsync(CancellationToken cancellationToken = default);
}
