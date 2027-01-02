// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Query;

/// <summary>Stores query audits. A stored audit cannot be changed.</summary>
public interface ILogQueryAuditStore
{
	/// <summary>Stores one audit.</summary>
	/// <param name="audit">The audit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the audit is stored. A caller returns no entries when it fails.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="audit"/> is <see langword="null"/>.</exception>
	Task RecordAsync(LogQueryAudit audit, CancellationToken cancellationToken = default);
}
