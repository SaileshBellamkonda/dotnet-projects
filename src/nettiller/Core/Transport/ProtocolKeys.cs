// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// The grammar of a protocol key, in one place: 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter.
/// </summary>
/// <remarks>
/// <para>
/// A key identifies a session protocol: the descriptor of the protocol carries it (<see cref="TransportDescriptor"/>), the transport factory is named by it, and the telemetry tag of the protocol is bounded by it. The core names no
/// protocol: the package of a protocol owns its key, as it owns its default port, and tells the core through its descriptor. Every door that takes a key (the descriptor, the telemetry name of the descriptor, the name given to a protocol
/// update) judges it here, so that the rule and its longest length are written once.
/// </para>
/// <para>
/// An underscore is not allowed: a key is one word, so it can never be mistaken for a device type key such as <c>cisco_ios</c>. A key is compared as it is written, ordinal and case-sensitive, which is sound because the grammar has no
/// capital; <see cref="Fold"/> lower-cases a name that a host wrote with capitals before it is judged.
/// </para>
/// </remarks>
internal static class ProtocolKeys
{
	/// <summary>The longest key.</summary>
	internal const int MAX_LENGTH = 32;

	private const string INVALID_KEY_MESSAGE = "A transport name is 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter; an underscore is not allowed.";

	/// <summary>Determines whether a string is a protocol key.</summary>
	/// <param name="key">The string, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when <paramref name="key"/> is 1 to <see cref="MAX_LENGTH"/> lower-case ASCII letters, digits or hyphens that starts with a letter; <see langword="false"/> otherwise, for <see langword="null"/> too.</returns>
	internal static bool IsValid([NotNullWhen(true)] string? key)
	{
		if (key is null || key.Length is 0 or > MAX_LENGTH || !char.IsAsciiLetterLower(key[0]))
		{
			return false;
		}

		foreach (char character in key)
		{
			if (!char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character != '-')
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>Requires that a string is a protocol key.</summary>
	/// <param name="key">The string.</param>
	/// <param name="paramName">The name of the parameter that carries it, for the exception.</param>
	/// <returns><paramref name="key"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="key"/> is not a key of the grammar; the message is fixed and never quotes the string.</exception>
	internal static string Require(string? key, string paramName)
	{
		ArgumentNullException.ThrowIfNull(key, paramName);

		return IsValid(key) ? key : throw new ArgumentException(INVALID_KEY_MESSAGE, paramName);
	}

	/// <summary>Lower-cases the ASCII capitals of a name, so that a name a host wrote with capitals is judged as the key it stands for.</summary>
	/// <param name="key">The name.</param>
	/// <returns><paramref name="key"/> itself when it holds no ASCII capital; otherwise a copy with each capital lower-cased. A character outside ASCII is never changed, whatever the current culture, so the grammar still refuses it afterwards.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	internal static string Fold(string key)
	{
		ArgumentNullException.ThrowIfNull(key);

		return key.AsSpan().ContainsAnyInRange('A', 'Z')
			? string.Create(key.Length, key, static (destination, source) =>
			{
				for (int index = 0; index < source.Length; index++)
				{
					destination[index] = char.IsAsciiLetterUpper(source[index]) ? char.ToLowerInvariant(source[index]) : source[index];
				}
			})
			: key;
	}
}
