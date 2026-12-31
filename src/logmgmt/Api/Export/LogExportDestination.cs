// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Export;

/// <summary>A receiver of OTLP over HTTP in JSON.</summary>
public sealed class LogExportDestination
{
	/// <summary>Gets or sets the address of the logs route, for example <c>https://collector:4318/v1/logs</c>.</summary>
	/// <value>An absolute https address.</value>
	public Uri? Url { get; set; }

	/// <summary>Gets the headers sent with each request, for example an authorization header. They are never logged.</summary>
	/// <value>Header names and values.</value>
	public Dictionary<string, string> Headers { get; } = [];

	/// <summary>Gets or sets whether <see cref="Url"/> may be plain http.</summary>
	/// <value><see langword="false"/> by default; entries and headers then travel readable.</value>
	public bool AllowInsecureHttp { get; set; }
}
