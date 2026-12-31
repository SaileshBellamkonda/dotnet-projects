// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api;

/// <summary>The settings of the log API.</summary>
public sealed class LogMgmtApiOptions
{
	/// <summary>Gets the scope that satisfies each policy.</summary>
	/// <value>By policy name, one of <see cref="LogMgmtApiPolicyNames"/>. A policy that is not listed needs the scope of its own name.</value>
	public Dictionary<string, string> PolicyScopes { get; } = [];

	/// <summary>Gets or sets a value indicating whether every caller passes every policy, for development only.</summary>
	/// <value><see langword="false"/> by default. <see langword="true"/> is refused outside the Development environment.</value>
	public bool DisableAuthorization { get; set; }

	/// <summary>Gets or sets the longest time range of one search.</summary>
	/// <value>31 days by default.</value>
	public TimeSpan MaximumRange { get; set; } = LogQuery.DEFAULT_MAXIMUM_RANGE;

	/// <summary>Gets the settings of the default redactor, which a host replaces by registering an <see cref="ILogRedactor"/>.</summary>
	public LogRedactionOptions Redaction { get; } = new();

	/// <summary>Gets the settings of export.</summary>
	/// <value>Without a destination, there is no export.</value>
	public LogExportOptions Exports { get; } = new();
}
