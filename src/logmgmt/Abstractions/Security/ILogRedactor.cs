// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Query;

namespace GoldBull.LogMgmt.Security;

/// <summary>Hides what a caller may not see of a log entry. Stored entries are never changed.</summary>
public interface ILogRedactor
{
	/// <summary>Gets a value indicating whether <see cref="Redact"/> can change a message.</summary>
	/// <value>
	/// When <see langword="true"/>, the text of a caller who may not read sensitive data is matched against redacted
	/// messages only, never against the full-text index, which holds the stored text.
	/// </value>
	bool MasksMessages { get; }

	/// <summary>Tells whether the values of a property key are hidden from a caller who may not read sensitive data.</summary>
	/// <param name="key">The property key, in any case of letters.</param>
	/// <returns><see langword="true"/> when they are; a filter on such a key is refused.</returns>
	bool IsSensitiveProperty(string key);

	/// <summary>Returns the entry as a caller may see it.</summary>
	/// <param name="record">The stored entry, which is not changed.</param>
	/// <param name="canReadSensitive">Whether the caller may read sensitive data.</param>
	/// <returns>A new entry; without the exception when <paramref name="canReadSensitive"/> is <see langword="false"/>.</returns>
	LogRecord Redact(LogRecord record, bool canReadSensitive);
}
