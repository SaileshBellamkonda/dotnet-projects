// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Export;

/// <summary>Sends entries to the destinations that the host configured.</summary>
public interface ILogExporter
{
	/// <summary>Tells whether a destination is configured.</summary>
	/// <param name="destination">The name.</param>
	/// <returns><see langword="true"/> when entries can be sent to it.</returns>
	bool HasDestination(string destination);

	/// <summary>Sends one batch: as many of the entries, from the first, as a batch may hold.</summary>
	/// <param name="destination">A configured destination.</param>
	/// <param name="entries">The entries, redacted for the caller already.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what was sent.</returns>
	/// <exception cref="LogExportException">Thrown when the receiver did not accept the batch.</exception>
	Task<LogExportSendResult> SendAsync(string destination, IReadOnlyList<LogExportEntry> entries, CancellationToken cancellationToken = default);
}
