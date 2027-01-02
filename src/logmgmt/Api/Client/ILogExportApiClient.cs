// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Client;

/// <summary>The export route of the log API.</summary>
public interface ILogExportApiClient
{
	/// <summary>Sends the entries of an arrival window to a destination, up to the bounds of one call.</summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what was sent. Look at its failure and whether more remains.</returns>
	[Post("/logmgmt/v1/exports")]
	Task<ApiResponse<LogExportResponse>> ExportAsync([Body] LogExportRequest request, CancellationToken cancellationToken = default);
}
