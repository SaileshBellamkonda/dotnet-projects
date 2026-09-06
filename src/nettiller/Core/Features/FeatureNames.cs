// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The grammar of the names that the feature model, the state sources and the inventory sources share.
/// </summary>
/// <remarks>
/// <para>
/// A name is one to 64 letters, digits, dots, hyphens or underscores, ASCII only. The name is part of a configuration path and of the text of a message, so nothing else is allowed, and a message that holds a name
/// holds nothing that came from a device or from a user.
/// </para>
/// </remarks>
public static class FeatureNames
{
	private const int MAX_LENGTH = 64;

	private const string UNNAMED_IMPLEMENTATION = "implementation";

	/// <summary>Gets whether a text is usable as a name.</summary>
	/// <param name="name">The text.</param>
	/// <returns><see langword="true"/> when it is one to 64 letters, digits, dots, hyphens and underscores.</returns>
	public static bool IsValidName(string? name) => !string.IsNullOrEmpty(name) && name.Length <= MAX_LENGTH && name.All(IsNameCharacter);

	/// <summary>Refuses a name that is not usable, with fixed text that does not repeat the name.</summary>
	/// <param name="name">The text.</param>
	/// <param name="parameterName">The name of the parameter that carries the text.</param>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is not a valid name.</exception>
	public static void Require(string? name, string parameterName)
	{
		ArgumentNullException.ThrowIfNull(name, parameterName);

		if (!IsValidName(name))
		{
			throw new ArgumentException($"The {parameterName} of a feature must be 1 to {MAX_LENGTH} letters, digits, dots, hyphens or underscores.", parameterName);
		}
	}

	/// <summary>Derives a name from the type of an implementation.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The simple name of the type with every character outside the grammar replaced by an underscore and cut to the longest length; <c>implementation</c> when nothing is left.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
	/// <remarks>The name of a generic type holds a backtick, and the name of an array holds brackets, so the simple name of a type is not always a valid name; this is how a verb that records the type of its implementation gets a key that the record helper accepts.</remarks>
	public static string OfType(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		string simple = type.Name;
		int length = Math.Min(simple.Length, MAX_LENGTH);
		if (length == 0)
		{
			return UNNAMED_IMPLEMENTATION;
		}

		Span<char> name = stackalloc char[MAX_LENGTH];
		for (int index = 0; index < length; index++)
		{
			name[index] = IsNameCharacter(simple[index]) ? simple[index] : '_';
		}

		return new string(name[..length]);
	}

	/// <summary>Derives a name from the kind of an item and the type of its implementation, so that items of different kinds on one seam cannot be taken for each other.</summary>
	/// <param name="kind">The kind, written in the grammar of a name, for example <c>audit-sink</c>.</param>
	/// <param name="type">The type.</param>
	/// <returns>The kind, a dot and the name of <paramref name="type"/> as <see cref="OfType(Type)"/> derives it, cut to the longest length.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="kind"/> or <paramref name="type"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="kind"/> is not a valid name.</exception>
	internal static string OfType(string kind, Type type)
	{
		Require(kind, nameof(kind));
		ArgumentNullException.ThrowIfNull(type);

		string name = kind + "." + OfType(type);
		return name.Length <= MAX_LENGTH ? name : name[..MAX_LENGTH];
	}

	/// <summary>Derives another name from a name, for a type whose name another type already holds, by ending it in a fingerprint of the type.</summary>
	/// <param name="name">The name that the type would have had: valid, at most 64 characters.</param>
	/// <param name="type">The type that needs a name of its own.</param>
	/// <param name="attempt">Zero for the first name; a larger number when the name of an earlier attempt is held by another type as well, which gives another fingerprint.</param>
	/// <returns>The name cut so that a hyphen and eight hexadecimal digits fit within the longest length, with that hyphen and the fingerprint of the assembly-qualified name of <paramref name="type"/> and of <paramref name="attempt"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="type"/> is <see langword="null"/>.</exception>
	/// <remarks>Two types can share a simple name (a closed generic type with another argument, or a type of another
	/// namespace), and a name is cut at the longest length, so the name of a type does not tell the types apart. The
	/// fingerprint is stable across runs, which a name that appears in a log must be.</remarks>
	internal static string WithFingerprint(string name, Type type, int attempt)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(type);

		string suffix = "-" + DriverFeatureKeys.Fingerprint($"{attempt}|{type.AssemblyQualifiedName ?? type.FullName ?? type.Name}");
		return (name.Length + suffix.Length <= MAX_LENGTH ? name : name[..(MAX_LENGTH - suffix.Length)]) + suffix;
	}

	private static bool IsNameCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_';
}
