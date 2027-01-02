// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Redaction;

/// <summary>The settings of the redaction of log entries that are read.</summary>
public sealed class LogRedactionOptions
{
	/// <summary>Gets the property keys whose values are masked, compared without regard to case.</summary>
	/// <value>By default the usual names of secrets; add or remove entries.</value>
	public IList<string> MaskedPropertyKeys { get; } =
		["password", "secret", "token", "authorization", "apikey", "api_key", "api-key", "api key", "cookie"];

	/// <summary>Gets the regular expressions whose matches are masked in messages and exception text, for every caller.</summary>
	/// <value>None by default. They have to compile as non-backtracking expressions; <c>(?i)</c> ignores case.</value>
	public IList<string> Patterns { get; } = [];

	/// <summary>Gets or sets the longest one pattern may work on one text before the whole text is masked.</summary>
	/// <value>100 milliseconds by default.</value>
	public TimeSpan PatternTimeout { get; set; } = TimeSpan.FromMilliseconds(100);

	/// <summary>Gets or sets a value indicating whether a caller who may read sensitive data sees the masked property values.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool ShowMaskedPropertiesToSensitiveReaders { get; set; }
}
