// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The rules that more than one part of a <see cref="PlatformDescriptor"/> applies to its members, in one place so that the messages agree; the four helpers that a package can validate its own records with are public.
/// </summary>
/// <remarks>
/// <para>
/// Every check adds to the collection it is given and does not throw for a value that breaks a rule, so the validator reports all problems of a descriptor at once. Messages are fixed text and never quote a value. The
/// checks that an extension of a platform (<see cref="IPlatformExtension"/>) can use to check its own members take the collection <see cref="IPlatformExtension.Validate"/> hands it, not only a list.
/// </para>
/// <para>
/// The public members are <see cref="Add"/>, <see cref="Command"/>, <see cref="Pattern"/> and <see cref="Copy"/>; the other rules, the constants and the helpers stay internal. An argument that a public check needs
/// to do its work (the collection and the path of each of them, and the message of <see cref="Add"/>) that is <see langword="null"/> is a mistake of the caller, not of the record, so the check refuses it with
/// <see cref="ArgumentNullException"/> instead of reporting it. The value that a check validates (a command, a pattern, a list to copy) may be <see langword="null"/>, which means that there is none.
/// </para>
/// </remarks>
public static class DescriptorChecks
{
	/// <summary>The longest key of a platform extension.</summary>
	internal const int MAX_EXTENSION_KEY_LENGTH = 64;

	/// <summary>The rule that a key of a platform extension breaks when <see cref="IsExtensionKey"/> is <see langword="false"/>.</summary>
	internal const string EXTENSION_KEY_MESSAGE = "An extension key is lower case: a letter, then letters, digits, dots, hyphens, and underscores, at most 64 characters.";

	/// <summary>The largest pseudo-terminal dimension the descriptor accepts (a terminal size is an unsigned 16-bit number).</summary>
	internal const int MAX_TERMINAL_DIMENSION = ushort.MaxValue;

	/// <summary>The longest settle time the descriptor accepts: a settle time is a pause after a match, and anything longer is a mistake.</summary>
	internal static readonly TimeSpan MaxSettle = TimeSpan.FromSeconds(10);

	/// <summary>Records that a member breaks a rule, so that the member is listed with the others in the report of the validation.</summary>
	/// <param name="violations">The collection that the violations are added to.</param>
	/// <param name="path">The member that breaks the rule.</param>
	/// <param name="message">The rule that is broken, as fixed text that does not quote a value.</param>
	/// <exception cref="ArgumentNullException"><paramref name="violations"/>, <paramref name="path"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
	public static void Add(ICollection<PlatformViolation> violations, string path, string message)
	{
		ArgumentNullException.ThrowIfNull(violations);
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(message);

		violations.Add(new PlatformViolation(path, message));
	}

	/// <summary>Validates each item of a list, and reports an item that is <see langword="null"/>.</summary>
	/// <typeparam name="T">The kind of item.</typeparam>
	/// <param name="violations">The list.</param>
	/// <param name="path">The member that holds the items; an item is reported at <c>path[index]</c>.</param>
	/// <param name="items">The items.</param>
	/// <param name="message">The rule that is broken by an item that is <see langword="null"/>.</param>
	/// <param name="validate">Validates one item, given the item, its path and the list.</param>
	internal static void ValidateEach<T>(List<PlatformViolation> violations, string path, IReadOnlyList<T> items, string message, Action<T, string, List<PlatformViolation>> validate)
		where T : class
	{
		for (int index = 0; index < items.Count; index++)
		{
			string itemPath = $"{path}[{index}]";
			if (items[index] is not { } item)
			{
				Add(violations, itemPath, message);
				continue;
			}

			validate(item, itemPath, violations);
		}
	}

	/// <summary>Checks that a regular expression held as text is usable: it is not empty, it is a valid expression for the options it is evaluated with, and it does not match the empty string.</summary>
	/// <param name="violations">The collection that a violation is added to.</param>
	/// <param name="path">The member that holds the expression.</param>
	/// <param name="pattern">The expression, or <see langword="null"/> when there is none.</param>
	/// <param name="options">The options it is evaluated with.</param>
	/// <param name="required"><see langword="true"/> when an absent expression is itself a violation; <see langword="false"/> accepts <see langword="null"/>, and an expression that is there is still checked.</param>
	/// <exception cref="ArgumentNullException"><paramref name="violations"/> or <paramref name="path"/> is <see langword="null"/>, whether or not the expression is required.</exception>
	public static void Pattern(ICollection<PlatformViolation> violations, string path, string? pattern, RegexOptions options, bool required = true)
	{
		ArgumentNullException.ThrowIfNull(violations);
		ArgumentNullException.ThrowIfNull(path);

		if (pattern is null && !required)
		{
			return;
		}

		if (Engine.PatternCheck.Problem(pattern, options) is { } reason)
		{
			Add(violations, path, $"The expression {reason}.");
		}
	}

	/// <summary>
	/// Checks that a command is one line of printable text: no line break and no control character other than a tab. A command that is <see langword="null"/>, empty or blank (white space only, a line break alone
	/// included) is treated as absent: it is reported only when <paramref name="required"/> is <see langword="true"/>.
	/// </summary>
	/// <param name="violations">The collection that a violation is added to.</param>
	/// <param name="path">The member that holds the command.</param>
	/// <param name="command">The command; <see langword="null"/>, empty or blank when there is none.</param>
	/// <param name="required"><see langword="true"/> when an absent command (<see langword="null"/>, empty or blank) is itself a violation; <see langword="false"/> accepts it, and a command that is not blank is still checked.</param>
	/// <exception cref="ArgumentNullException"><paramref name="violations"/> or <paramref name="path"/> is <see langword="null"/>, whether or not the command is required.</exception>
	public static void Command(ICollection<PlatformViolation> violations, string path, string? command, bool required = true)
	{
		ArgumentNullException.ThrowIfNull(violations);
		ArgumentNullException.ThrowIfNull(path);

		if (string.IsNullOrWhiteSpace(command))
		{
			if (required)
			{
				Add(violations, path, "A command is required.");
			}

			return;
		}

		if (HasControlCharacter(command))
		{
			Add(violations, path, "A command must be one line of printable text: no line break and no control character other than a tab.");
		}
	}

	/// <summary>Checks that a duration is positive.</summary>
	/// <param name="violations">The list.</param>
	/// <param name="path">The member.</param>
	/// <param name="value">The duration.</param>
	internal static void Positive(ICollection<PlatformViolation> violations, string path, TimeSpan value)
	{
		if (value <= TimeSpan.Zero)
		{
			Add(violations, path, "The duration must be positive.");
		}
	}

	/// <summary>Checks that a settle time is within bounds.</summary>
	/// <param name="violations">The list.</param>
	/// <param name="path">The member.</param>
	/// <param name="value">The settle time.</param>
	internal static void Settle(ICollection<PlatformViolation> violations, string path, TimeSpan value)
	{
		if (value < TimeSpan.Zero || value > MaxSettle)
		{
			Add(violations, path, $"The settle time must be between zero and {MaxSettle.TotalSeconds:0} seconds.");
		}
	}

	/// <summary>Determines whether text holds a control character other than a tab.</summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	internal static bool HasControlCharacter(string text)
	{
		foreach (char character in text)
		{
			if (char.IsControl(character) && character != '\t')
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Determines whether text is a key a platform extension can be held under.</summary>
	/// <param name="key">The text, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when it is a lower-case ASCII letter followed by at most <see cref="MAX_EXTENSION_KEY_LENGTH"/> - 1 lower-case ASCII letters, digits, dots, hyphens, and underscores.
	/// </returns>
	internal static bool IsExtensionKey(string? key)
	{
		if (string.IsNullOrEmpty(key) || key.Length > MAX_EXTENSION_KEY_LENGTH || !char.IsAsciiLetterLower(key[0]))
		{
			return false;
		}

		foreach (char character in key)
		{
			if (!char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character is not ('.' or '-' or '_'))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>Copies the extensions of a descriptor so that it cannot be changed through the dictionary its creator kept.</summary>
	/// <param name="source">The dictionary, or <see langword="null"/> for none.</param>
	/// <returns>A frozen dictionary that compares keys by exact text, which is the shared empty one when <paramref name="source"/> is <see langword="null"/> or empty.</returns>
	internal static IReadOnlyDictionary<string, IPlatformExtension> CopyExtensions(IReadOnlyDictionary<string, IPlatformExtension>? source) =>
		source is null or { Count: 0 } ? FrozenDictionary<string, IPlatformExtension>.Empty : source.ToFrozenDictionary(StringComparer.Ordinal);

	/// <summary>Copies a list so that a record cannot be changed through the list its creator kept.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="source">The list, or <see langword="null"/> for none.</param>
	/// <returns>A new read-only list that holds the elements <paramref name="source"/> held at the call; it is empty when <paramref name="source"/> is <see langword="null"/>.</returns>
	public static IReadOnlyList<T> Copy<T>(IEnumerable<T>? source) => source is null ? [] : [.. source];
}
