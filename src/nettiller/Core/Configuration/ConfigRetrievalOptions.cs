// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Options for reading a device configuration with <see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, ConfigRetrievalOptions, CancellationToken)"/>.
/// </summary>
/// <remarks>
/// <para>
/// A driver knows the command that displays the configuration of its platform, and the one-argument overload uses it. Some platforms
/// have none (<c>linux</c>, <c>generic</c>): there the caller names the command, for example <c>cat /etc/hostname</c> or
/// <c>cat /etc/ssh/sshd_config</c>. The command is also a way to read a part of the configuration (for example
/// <c>show running-config | section bgp</c>) or a non-default view.
/// </para>
/// <para>
/// The values are checked when they are set, so an invalid option never reaches a device: the command must be a single line without
/// control characters, because a line break would send a second command.
/// </para>
/// <para>
/// <b>Keyed hash.</b> The hash of a snapshot covers the unredacted text, and a plain hash of text that holds secrets lets anyone who sees the hash test a guess of a weak secret offline.
/// <see cref="KeyedHash"/> replaces it with HMAC-SHA256 under <see cref="HashKey"/> (<see cref="ConfigHash.ComputeKeyed(string, ReadOnlySpan{byte})"/>): the snapshot then carries no plain digest at all, and
/// <see cref="ConfigSnapshot.IsKeyedHash"/> says so. The option is opt-in and all or nothing. Switching it on without a key, or giving a key without switching it on, is a configuration error and fails before the
/// device is contacted, because a missing key that silently produced plain hashes would defeat the point. Hashes made with different keys, or one with and one without, are not comparable.
/// </para>
/// <para>
/// The key is only read, never copied: the caller owns the bytes and may clear them after the call. It is not part of <see cref="ToString"/>, of an exception message, or of a log line.
/// </para>
/// </remarks>
public sealed record ConfigRetrievalOptions
{
	/// <summary>Gets the command that displays the configuration.</summary>
	/// <value>
	/// A single command line without control characters (no line break, no tab), or <see langword="null"/> (the default) to use the
	/// command of the device type's driver. A device type whose driver has no such command fails with
	/// <see cref="DeviceUnsupportedException"/> unless this is set.
	/// </value>
	/// <exception cref="ArgumentException">Thrown when the value is empty or white space, or contains a control character.</exception>
	public string? Command
	{
		get;
		init => field = Validate(value);
	}

	/// <summary>Gets the longest time to wait for the device to print the configuration.</summary>
	/// <value>
	/// A positive <see cref="TimeSpan"/>, or <see langword="null"/> (the default) for the driver's own limit
	/// (<see cref="DeviceDriver.ConfigRetrievalTimeout"/>, 100 seconds unless the description of the platform says otherwise: <see cref="TimingSpec.ConfigRetrievalTimeout"/>). Raise it for a configuration that a device prints slowly.
	/// </value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is zero or negative.</exception>
	public TimeSpan? ReadTimeout
	{
		get;
		init
		{
			if (value is { } timeout)
			{
				ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero, nameof(ReadTimeout));
			}

			field = value;
		}
	}

	/// <summary>Gets whether the hash of the snapshot is a keyed hash (HMAC-SHA256) instead of a plain SHA-256.</summary>
	/// <value><see langword="false"/> by default. When <see langword="true"/>, <see cref="HashKey"/> must hold a key of at least <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> bytes.</value>
	public bool KeyedHash { get; init; }

	/// <summary>Gets the key of the keyed hash.</summary>
	/// <value>
	/// At least <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> bytes (32 random bytes are a good key) when <see cref="KeyedHash"/> is on; empty (the default) otherwise. The options keep the reference, not a copy.
	/// </value>
	public ReadOnlyMemory<byte> HashKey { get; init; }

	/// <summary>Checks that the keyed hash is either switched off with no key, or switched on with a usable one.</summary>
	/// <exception cref="ArgumentException">
	/// <see cref="KeyedHash"/> is on and <see cref="HashKey"/> is missing or shorter than <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> bytes, or <see cref="HashKey"/> is set while <see cref="KeyedHash"/> is off. The message is
	/// fixed text and never carries the key.
	/// </exception>
	internal void ThrowIfHashKeyInvalid()
	{
		if (KeyedHash)
		{
			ConfigHash.ThrowIfKeyTooShort(HashKey.Span);
		}
		else if (!HashKey.IsEmpty)
		{
			throw new ArgumentException("A hash key is set while keyed hashing is off: set KeyedHash, or remove the key, so that no snapshot silently carries a plain hash.", nameof(HashKey));
		}
	}

	/// <summary>Prints the members that are safe to print: never the key.</summary>
	/// <param name="builder">The builder the members are appended to.</param>
	/// <returns><see langword="true"/> when a member was printed.</returns>
	private bool PrintMembers(StringBuilder builder)
	{
		_ = builder.Append(CultureInfo.InvariantCulture, $"{nameof(Command)} = {Command}, {nameof(ReadTimeout)} = {ReadTimeout}, {nameof(KeyedHash)} = {KeyedHash}");
		return true;
	}

	private static string? Validate(string? value)
	{
		if (value is null)
		{
			return null;
		}

		ArgumentException.ThrowIfNullOrWhiteSpace(value);
		foreach (char character in value)
		{
			if (char.IsControl(character))
			{
				// The message names no part of the command: a command can carry a secret.
				throw new ArgumentException("The configuration command must be a single line without control characters (line breaks and tabs included).", nameof(value));
			}
		}

		return value;
	}
}
