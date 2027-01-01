// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Export;

/// <summary>Where entries may be exported to, and the bounds of one export call. A caller names a destination, never a URL.</summary>
public sealed class LogExportOptions
{
	/// <summary>Gets the destinations by name. Without one, there is no export.</summary>
	/// <value>Names of up to 255 characters.</value>
	public Dictionary<string, LogExportDestination> Destinations { get; } = [];

	/// <summary>Gets or sets how long before now an arrival window must end.</summary>
	/// <value>15 minutes by default, so that writes of that time are committed.</value>
	public TimeSpan GracePeriod { get; set; } = TimeSpan.FromMinutes(15);

	/// <summary>Gets or sets the most batches one call sends.</summary>
	/// <value>At least 1; 20 by default.</value>
	public int MaximumBatches { get; set; } = 20;

	/// <summary>Gets or sets the time after which a call starts no further batch.</summary>
	/// <value>More than zero; 1 minute by default.</value>
	public TimeSpan TimeLimit { get; set; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets or sets the longest one request to a receiver may take.</summary>
	/// <value>More than zero; 30 seconds by default.</value>
	public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
