// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Connections;

/// <summary>
/// A named connection to an external service: what kind of service it is, how to reach it and which steps may use it.
/// </summary>
/// <remarks>
/// <para>
/// The definition keeps copies of the settings and lists it is given. Its text form holds the name and the type only, so that logging it shows no setting.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record ConnectionDefinition
{
	private const int MAX_NAME_LENGTH = 64;

	/// <summary>Gets the name of the connection: 1 to 64 ASCII letters, digits, <c>.</c>, <c>_</c> or <c>-</c>.</summary>
	/// <exception cref="ArgumentNullException">Thrown when the value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the value breaks the rule.</exception>
	public required string Name
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			if (!IsValidName(value))
			{
				throw new ArgumentException("A connection name has 1 to 64 ASCII letters, digits, '.', '_' or '-'.", nameof(value));
			}

			field = value;
		}
	}

	/// <summary>Gets the type of the connection, an open string such as <c>http</c> or <c>imap</c>.</summary>
	public required string Type { get; init; }

	/// <summary>Gets the settings. A key uses <c>:</c> between levels and compares without case.</summary>
	/// <exception cref="ArgumentNullException">Thrown when the value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when two keys differ in case only.</exception>
	public IReadOnlyDictionary<string, string> Settings
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			Dictionary<string, string> copy = new(StringComparer.OrdinalIgnoreCase);
			foreach (KeyValuePair<string, string> setting in value)
			{
				if (!copy.TryAdd(setting.Key, setting.Value))
				{
					throw new ArgumentException("Two settings have keys that differ in case only.", nameof(value));
				}
			}

			field = copy.AsReadOnly();
		}
	} = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase).AsReadOnly();

	/// <summary>Gets the names and patterns of the steps that may use the connection; empty admits every caller of an unguarded type.</summary>
	/// <value>In a pattern <c>*</c> stands for any characters. A step registered under a service key has the key in its name.</value>
	public IReadOnlyList<string> AllowedSteps
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			field = Array.AsReadOnly<string>([.. value]);
		}
	} = [];

	/// <summary>Gets the prefixes of the step names that own the type of the connection; empty when the type is not guarded.</summary>
	public IReadOnlyList<string> OwnerStepPrefixes
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			field = Array.AsReadOnly<string>([.. value]);
		}
	} = [];

	/// <summary>Decides whether a step may use the connection.</summary>
	/// <param name="stepName">The registered name of the step, a service key prefix included, or <see langword="null"/> when the caller has none.</param>
	/// <returns><see langword="true"/> when the step may use the connection.</returns>
	/// <remarks>
	/// <para>
	/// Without <see cref="AllowedSteps"/> every caller is admitted; with a list, a caller needs a name that an entry matches, compared by the character.
	/// </para>
	/// <para>
	/// A guarded type, one with <see cref="OwnerStepPrefixes"/>, refuses a caller without a name. A step whose name starts with an owner prefix is decided as above;
	/// any other step is admitted only when a list is set and matches it.
	/// </para>
	/// </remarks>
	public bool AllowsStep(string? stepName)
	{
		bool guarded = OwnerStepPrefixes.Count > 0;
		if (AllowedSteps.Count == 0 && !guarded)
		{
			return true;
		}

		if (stepName is null)
		{
			return false;
		}

		return AllowedSteps.Count == 0
			? OwnerStepPrefixes.Any(prefix => stepName.StartsWith(prefix, StringComparison.Ordinal))
			: AllowedSteps.Any(pattern => Matches(pattern, stepName));
	}

	internal static bool IsValidName(string name) =>
		name.Length is > 0 and <= MAX_NAME_LENGTH && name.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

	// Two cursors and one remembered '*', so the cost is at most the product of the two lengths. A regular expression built from a pattern could backtrack
	// without limit.
	private static bool Matches(string pattern, string name)
	{
		int patternIndex = 0;
		int nameIndex = 0;
		int afterStar = -1;
		int starEnd = 0;

		while (nameIndex < name.Length)
		{
			if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
			{
				afterStar = ++patternIndex;
				starEnd = nameIndex;
			}
			else if (patternIndex < pattern.Length && pattern[patternIndex] == name[nameIndex])
			{
				patternIndex++;
				nameIndex++;
			}
			else if (afterStar >= 0)
			{
				// Let the last '*' take one more character and try the rest of the pattern again.
				nameIndex = ++starEnd;
				patternIndex = afterStar;
			}
			else
			{
				return false;
			}
		}

		return pattern.AsSpan(patternIndex).TrimStart('*').IsEmpty;
	}

	// The settings can hold secrets, and the lists name what the host allows, so neither is printed.
	private bool PrintMembers(StringBuilder builder)
	{
		_ = builder.Append("Name = ").Append(Name).Append(", Type = ").Append(Type);
		return true;
	}
}
