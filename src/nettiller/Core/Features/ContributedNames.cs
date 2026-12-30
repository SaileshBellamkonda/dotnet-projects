// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The name policy of the work that a package contributes to an engine: the shape of a name, the pack that owns it, the names that first-party work reserves, the version, and the operation a name is metered under.
/// </summary>
/// <remarks>
/// <para>
/// A name is the pack of the package and one or more segments, joined by slashes: <c>Acme/Echo</c>, <c>Acme/Audit/Write</c>. The pack is letters and digits that start with a letter, and so is every segment; a name has at least two segments and
/// at most 128 characters, because the name feeds the names of instruments and spans and the text of logs, and the operation that a name is metered under writes each slash as a dot. A name always starts with its pack and a slash, so a package
/// can only name work inside its own pack, and the first segment of every name is the pack.
/// </para>
/// <para>
/// Some first segments belong to first-party work (see <see cref="IsReservedPack"/>), and no segment after the pack is <c>NetTiller</c>: the first-party names of a keyed credential domain are <c>{key}/NetTiller/...</c>, so a pack named like a key
/// and a name with a <c>NetTiller</c> segment would reproduce one. The version is <c>V</c> and a whole number without a leading zero. These rules are checked on the name as the attribute of the package declares it, before the service key is put in
/// front of it; the ledgers of <see cref="Contributions"/> check the names that the engine registers.
/// </para>
/// <para>
/// The texts of the problems are fixed. The only values they hold are the pack, once it has passed its own grammar, and the reserved word that a name starts with; a value that failed its grammar (a name with a line break, a text of any length)
/// is never repeated, so nothing but what the author wrote as a constant reaches a log or an exception.
/// </para>
/// </remarks>
public static class ContributedNames
{
	private const int MAX_NAME_LENGTH = 128;

	// A pack leads a name of at least two segments, so a longer pack could not lead any name.
	private const int MAX_PACK_LENGTH = MAX_NAME_LENGTH - 2;

	private const int MAX_SHOWN_LENGTH = 64;

	private const char SEPARATOR = '/';

	private const string NETTILLER = "NetTiller";

	private const string PACK_SHAPE = "The pack must be letters and digits that start with a letter, at most 126 characters.";

	private const string NETTILLER_SEGMENT = "The name contains the segment 'NetTiller', which first-party names use. Rename the segment.";

	private const string VERSION = "The version must be V followed by a whole number without a leading zero, for example 'V1'.";

	// The reserved first segments below are the first segments that first-party work uses and that the core can name, and the segment that names the durable task engine: compared without regard to case, so that two names that only differ in case do not both pass. The set is not every
	// first segment in use: a first segment that the vocabulary of the core purity rule forbids as a word cannot be written here, so a segment of that kind is not reserved by this class.
	private static readonly string[] _reservedWords =
	[
		NETTILLER,
		"ITSM",
		"ServiceNow",
		"Workflow",
		"Orchestration",
		"Database",
		"Email",
		"DTFx",
		"Connections",
		"Http",
		"OpsRotaPlus",
		"Rest",
		"RestPublished",
		"Transform",
		"Files",
		"Ftp",
		"Script",
		"Crypto",
		"Webhook",
		"Slack",
		"Teams",
		"GitHub",
		"GitLab",
		"AzureDevOps",
		"Jira",
		"JiraServiceDesk",
		"PowerShell",
		"Terraform",
		"Kubernetes",
		"Ldap",
		"Entra",
		"Ansible",
		"Container",
		"RabbitMq",
		"S3",
		"AzureBlob",
		"Kafka",
		"Sqs",
		"ServiceBus",
	];

	private static readonly FrozenSet<string> _reserved = _reservedWords.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

	/// <summary>Checks the pack, the name and the version of a contribution against the name policy.</summary>
	/// <param name="pack">The pack of the package: letters and digits that start with a letter, which no first-party work reserves.</param>
	/// <param name="name">The name of the work as its attribute declares it, without a service key: the pack, a slash and one or more segments.</param>
	/// <param name="version">The version of the work: <c>V</c> and a whole number without a leading zero.</param>
	/// <returns>The problems, as fixed texts, in the order of the pack, the name and the version; empty when the policy is met.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="pack"/>, <paramref name="name"/> or <paramref name="version"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The method does not throw for a value that breaks the policy; it reports the problem, so that an author sees everything that is wrong in one run. Every rule that is broken reports its own text, once: a reserved pack that leads the name is reported
	/// once, as the reserved first segment of the name, and a name that starts with a reserved word under another pack is reported twice, as a name that the pack does not lead and as a reserved word.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<string> Validate(string pack, string name, string version)
	{
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(version);

		List<string> problems = [];
		bool packValid = IsPack(pack);
		bool shapeValid = HasShape(name);
		string? first = shapeValid ? name[..name.IndexOf(SEPARATOR, StringComparison.Ordinal)] : null;
		bool firstReserved = first is not null && _reserved.Contains(first);

		if (!packValid)
		{
			problems.Add(PACK_SHAPE);
		}
		else if (_reserved.Contains(pack) && !firstReserved)
		{
			problems.Add(ReservedPack(pack));
		}

		if (!shapeValid || (packValid && !name.StartsWith(pack + SEPARATOR, StringComparison.Ordinal)))
		{
			problems.Add(Shape(packValid ? pack : null));
		}

		if (firstReserved)
		{
			problems.Add($"The name starts with '{first}', which first-party steps, activities and workflows reserve. Start the name with the pack name of the package.");
		}

		if (shapeValid && HasNetTillerSegmentAfterThePack(name))
		{
			problems.Add(NETTILLER_SEGMENT);
		}

		if (!IsVersion(version))
		{
			problems.Add(VERSION);
		}

		return problems;
	}

	/// <summary>Gets whether a pack name is one that first-party work reserves.</summary>
	/// <param name="pack">The pack name.</param>
	/// <returns><see langword="true"/> when first-party work uses the name, whatever its case: a pack cannot take it, and neither can a credential domain key of a contribution; otherwise <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="pack"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The reserved words are the reserved first segments that first-party steps, activities, workflows and orchestrations use, among them the segment of NetTiller itself, and the name of the durable task engine. They are the segments that the core can name: a first segment that
	/// first-party work uses and that the core is not allowed to write as a word is not in the set, so the method returns <see langword="false"/> for it. A word that only contains a reserved word is not reserved.
	/// </remarks>
	public static bool IsReservedPack(string pack)
	{
		ArgumentNullException.ThrowIfNull(pack);

		return _reserved.Contains(pack);
	}

	/// <summary>Gets the name that the engine registers a step or an activity under.</summary>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="name">The name of the work as its attribute declares it.</param>
	/// <returns>The service key, a slash and the name when the domain has a key that is not blank; the name alone otherwise. A workflow and an orchestration are registered under their name alone, whatever the key.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <remarks>The engines treat a blank service key as no key, and so does this method.</remarks>
	public static string FinalName(string? serviceKey, string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return string.IsNullOrWhiteSpace(serviceKey) ? name : $"{serviceKey}{SEPARATOR}{name}";
	}

	/// <summary>Gets the operation that a step or an activity is metered under.</summary>
	/// <param name="name">The name of the work as its attribute declares it.</param>
	/// <returns>The name in lower case with each slash written as a dot, for example <c>sample.echo</c> for <c>Sample/Echo</c>; the instruments and the spans of the work are named after it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is not shaped as the policy requires (at least two segments of letters and digits that start with a letter, at most 128 characters); the text of the exception does not repeat the name.</exception>
	/// <remarks>The operation is derived only from a name that passed the shape rule, so that text that came from a request can never create an instrument.</remarks>
	public static string OperationFor(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		if (!HasShape(name))
		{
			throw new ArgumentException(Shape(null), nameof(name));
		}

		// The name is ASCII at this point, so lower case is one bit and does not depend on a culture.
		return string.Create(name.Length, name, static (span, source) =>
		{
			for (int index = 0; index < span.Length; index++)
			{
				char character = source[index];
				span[index] = character == SEPARATOR ? '.' : char.IsAsciiLetterUpper(character) ? (char)(character | 0x20) : character;
			}
		});
	}

	/// <summary>Gets the problem with a pack, for a registration that refuses it as an argument.</summary>
	/// <param name="pack">The pack.</param>
	/// <returns>The fixed text of the problem; <see langword="null"/> when the pack is well shaped and not reserved.</returns>
	internal static string? PackProblem(string pack) => !IsPack(pack) ? PACK_SHAPE : _reserved.Contains(pack) ? ReservedPack(pack) : null;

	/// <summary>Gets whether a service key can be the credential domain of a contribution.</summary>
	/// <param name="key">The service key, or <see langword="null"/> for the default domain.</param>
	/// <returns><see langword="true"/> when the key is <see langword="null"/>, or is not blank, holds no slash and is not a word that first-party work reserves; otherwise <see langword="false"/>.</returns>
	/// <remarks>
	/// The key is the separator of the final name of a step: the key <c>a/b</c> with the name <c>c</c> and the key <c>a</c> with the name <c>b/c</c> are both <c>a/b/c</c>, and the key <c>NetTiller</c> with the name <c>Command/Send</c> is the name of a
	/// first-party step.
	/// </remarks>
	internal static bool IsDomainKey(string? key) => key is null || (!string.IsNullOrWhiteSpace(key) && !key.Contains(SEPARATOR, StringComparison.Ordinal) && !_reserved.Contains(key));

	/// <summary>Writes text so that it is safe to repeat in a message: printable ASCII only, cut to a short length.</summary>
	/// <param name="text">The text, which can be anything a host configured.</param>
	/// <returns>The text with every character outside the printable ASCII range written as a question mark, cut to 64 characters.</returns>
	internal static string Shown(string text) =>
		string.Create(Math.Min(text.Length, MAX_SHOWN_LENGTH), text, static (span, source) =>
		{
			for (int index = 0; index < span.Length; index++)
			{
				span[index] = source[index] is >= '!' and <= '~' ? source[index] : '?';
			}
		});

	private static string Shape(string? pack) =>
		$"The name must have the form '{pack ?? "Pack"}/Segment', with segments of letters and digits that start with a letter, at most {MAX_NAME_LENGTH} characters in all.";

	private static string ReservedPack(string pack) =>
		$"The pack '{pack}' is a name that first-party steps, activities and workflows reserve. Choose the pack name of the package.";

	private static bool IsPack(string pack) => pack.Length <= MAX_PACK_LENGTH && IsSegment(pack);

	private static bool IsSegment(ReadOnlySpan<char> segment)
	{
		if (segment.IsEmpty || !char.IsAsciiLetter(segment[0]))
		{
			return false;
		}

		foreach (char character in segment[1..])
		{
			if (!char.IsAsciiLetterOrDigit(character))
			{
				return false;
			}
		}

		return true;
	}

	private static bool HasShape(string name)
	{
		if (name.Length > MAX_NAME_LENGTH)
		{
			return false;
		}

		ReadOnlySpan<char> text = name;
		int segments = 0;
		foreach (Range range in text.Split(SEPARATOR))
		{
			if (!IsSegment(text[range]))
			{
				return false;
			}

			segments++;
		}

		return segments >= 2;
	}

	private static bool HasNetTillerSegmentAfterThePack(string name)
	{
		ReadOnlySpan<char> text = name;
		bool first = true;
		foreach (Range range in text.Split(SEPARATOR))
		{
			if (first)
			{
				first = false;
			}
			else if (text[range].Equals(NETTILLER, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsVersion(string version)
	{
		if (version.Length < 2 || version[0] != 'V' || version[1] is < '1' or > '9')
		{
			return false;
		}

		foreach (char character in version.AsSpan(2))
		{
			if (!char.IsAsciiDigit(character))
			{
				return false;
			}
		}

		return true;
	}
}
