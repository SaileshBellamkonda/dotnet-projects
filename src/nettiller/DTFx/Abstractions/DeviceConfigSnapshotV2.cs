// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a redacted snapshot of a network device's configuration together with a hash of the full configuration.
/// </summary>
/// <param name="Text">The redacted configuration text, capped to the configured maximum length.</param>
/// <param name="Sha256">The upper-case hexadecimal SHA-256 hash of the <em>normalized, unredacted</em> full configuration text.</param>
/// <param name="Source">Which configuration was read.</param>
/// <param name="Redacted"><see langword="true"/> if secret-bearing lines were masked in <see cref="Text"/>.</param>
/// <param name="Truncated"><see langword="true"/> if <see cref="Text"/> was truncated to the configured maximum length.</param>
/// <param name="Length">The length, in characters, of the full redacted configuration before truncation.</param>
/// <param name="Duration">The wall-clock time reading the configuration took.</param>
/// <remarks>
/// <para>
/// The DTFx orchestration history is not a secrets store, so the text that is returned has had secret-bearing lines
/// masked and configured secret values scrubbed. The hash is computed over the normalized <em>unredacted</em> text before
/// redaction and truncation, so two snapshots with equal <see cref="Sha256"/> values are the same configuration even when
/// <see cref="Text"/> is truncated; it is the value to compare for drift detection.
/// </para>
/// </remarks>
/// <seealso cref="DeviceGetConfigRequestV2"/>
public sealed record DeviceConfigSnapshotV2(
	string Text,
	string Sha256,
	DeviceConfigSource Source = DeviceConfigSource.Running,
	bool Redacted = true,
	bool Truncated = false,
	int Length = 0,
	TimeSpan Duration = default
	) : BaseResult
{
	/// <summary>
	/// Gets or sets whether <see cref="Sha256"/> is a keyed hash (HMAC-SHA256 under the key of the worker) instead of a plain SHA-256.
	/// </summary>
	/// <value><see langword="true"/> when the request asked for the keyed hash and the worker made it; <see langword="false"/> otherwise, including for a worker that predates the option. Hashes of both kinds are not comparable.</value>
	public bool KeyedHash { get; init; }
}
