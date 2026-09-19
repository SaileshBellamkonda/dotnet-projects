// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The list of the commands that are too dangerous to send to the devices of one platform, as data that is attached to the platform: a command that a list denies is refused before anything is sent.
/// </summary>
/// <remarks>
/// <para>
/// The list is an <see cref="IPlatformExtension"/> held under the key <see cref="KEY"/>. The verbs of this package attach one to a platform of the container (<see cref="DenyListsBuilderExtensions.AddDangerousCommandLists(IDriversBuilder)"/>), and
/// the command policy and the session write gate that this package registers read it back from the description of the platform that a request or a session is for, so a list of <c>cisco_ios</c> is the list of every request for that platform, over SSH and over
/// Telnet alike: a list belongs to the base device type and never to a protocol. Like every extension the list is <b>pure data</b>, an immutable record, and it is not a regular expression or a delegate.
/// </para>
/// <para>
/// <b>What a command is matched against.</b> A pattern is plain command text. A command is denied when, with the white space around it cut and every run of white space inside it taken for one space, it is equal to a pattern or begins with a pattern that
/// is followed by white space, the letter case ignored. White space is what <see cref="char.IsWhiteSpace(char)"/> says it is, so a no-break space or an em space is a space. So <c>reload</c> denies <c>reload</c>, <c>RELOAD</c> and <c>reload in 5</c>, and does not deny
/// <c>reloading</c>, <c>reload-cause</c> or <c>show reload</c>. A text of several lines is judged line by line, and denied when any of its lines is: a carriage return or a line feed ends a line, so a raw write that holds a dangerous line after a safe one is denied.
/// </para>
/// <para>
/// <b>What a pattern does not reach.</b> The match is on the text of the command, from its start, and on nothing else. A pattern is a prefix, so these are not matched: a command after a shell separator (<c>uptime; reboot</c>, <c>uptime &amp;&amp; reboot</c>), a command given
/// by its path (<c>/sbin/reboot</c>) or through another command (<c>sudo -n reboot</c>; <c>sudo reboot</c> and <c>systemctl reboot</c> are matched only because a list names them), the flags of a command in another order (<c>rm -fr /</c>), an abbreviation that a device accepts
/// (<c>wr er</c>), a form that needs a word boundary the text does not have (<c>rm -rf /*</c> is not <c>rm -rf /</c>, so a list names it too) and a command that no pattern names. A list is a guard against a slip of the hand and not an authorization system, so keep the
/// authorization of the device (AAA, command sets) in force as well.
/// </para>
/// <para>
/// <b>Control characters.</b> A raw write (<see cref="WriteKind.Raw"/>, the write of a session that a caller holds) is not validated by the core, so a control character in it is not matched: a NUL, a backspace, Ctrl-U or an ESC editing sequence in front of or inside a
/// command can make a device, or a transport that discards or applies it, run a command that a list denies. A command, a configuration line, the command that enters configuration mode and the command of a configuration read are validated by the core and cannot carry
/// one. The gate of the policy engine has the same limit.
/// </para>
/// <para>
/// <b>Verification.</b> <see cref="Unverified"/> is the statement of where the commands come from: it says that they have been checked neither against a device of the platform nor against the documentation of the vendor. A list that is not marked is not thereby
/// checked; it only has not been marked. The library lists that no integration test checks against a device are marked.
/// </para>
/// <para>
/// <b>Equality.</b> A list is immutable; change one with a <see langword="with"/> expression. The collection is copied when it is assigned, and two lists are equal when their commands are equal, in order, and so is the verification flag, because attachments to a
/// platform are collapsed when they are equal and a plugin is configured once for each credential domain it is added to.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
[SuppressMessage("Naming", "CA1708:Identifiers should differ by more than case", Justification = "KEY is the constant of the repository's UPPER_SNAKE_CASE rule and Key is the member that IPlatformExtension requires; the second returns the first.")]
public sealed record DangerousCommandList : IPlatformExtension
{
	/// <summary>The key the list is held under in <see cref="PlatformDescriptor.Extensions"/>.</summary>
	public const string KEY = "dangerous-commands";

	/// <summary>The message of a list that holds no command.</summary>
	internal const string EMPTY_LIST_MESSAGE = "A list of dangerous commands holds at least one command.";

	/// <summary>The message of a list that holds more commands than a list may.</summary>
	internal const string TOO_MANY_MESSAGE = "A list of dangerous commands holds at most 1024 commands.";

	/// <summary>The message of a command that is null, empty or white space.</summary>
	internal const string BLANK_MESSAGE = "A dangerous command is not empty and not white space.";

	/// <summary>The message of a command that is longer than a command may be.</summary>
	internal const string TOO_LONG_MESSAGE = "A dangerous command has at most 1024 characters.";

	/// <summary>The message of a command that is not one line of printable text.</summary>
	internal const string NOT_PRINTABLE_MESSAGE = "A dangerous command is one line of printable text.";

	private string[] _patterns = [];

	/// <summary>Gets the key the list is held under.</summary>
	/// <value><see cref="KEY"/>, whatever the content of the list.</value>
	public string Key => KEY;

	/// <summary>Gets the commands that the list denies.</summary>
	/// <value>
	/// A list of at least one and at most 1024 commands, each of 1 to 1024 characters of printable text on one line (see the remarks of the type for how a command is matched). The list is copied when it is assigned. The options of the package
	/// (<see cref="DenyListsOptions"/>) set the limits that a list is held to when the container starts, and they are lower than these.
	/// </value>
	/// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
	public required IReadOnlyList<string> Commands
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			field = [.. value];
			_patterns = [.. field.Select(static command => Normalize(command))];
		}
	}

	/// <summary>Gets whether the commands of the list have been checked neither against a device of the platform nor against the documentation of the vendor.</summary>
	/// <value><see langword="true"/> for a list that is a draft in that sense; <see langword="false"/> (the default) for a list that nobody marked, which does not say that it has been checked.</value>
	public bool Unverified { get; init; }

	/// <summary>Determines whether the list denies a command.</summary>
	/// <param name="command">The command as it is typed to the device, or a text of several lines that the device takes for several commands.</param>
	/// <returns>
	/// <see langword="true"/> when a line of the text is equal to a command of the list, or begins with one that is followed by white space, after the white space around the line is cut and every run of white space inside it is taken for one space, the letter case
	/// ignored. A carriage return and a line feed end a line.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	/// <remarks>The match is on text alone, from the start of a line: an abbreviation, an alias, a command after a shell separator or with a word in front of it is not matched. A command of the list that is empty or white space matches nothing.</remarks>
	public bool Denies(string command)
	{
		ArgumentNullException.ThrowIfNull(command);

		// A device takes every line of a text for a command of its own, so the text is denied as soon as one of its lines is.
		ReadOnlySpan<char> rest = command;
		while (true)
		{
			int end = rest.IndexOfAny('\r', '\n');
			if (DeniesLine(end < 0 ? rest : rest[..end]))
			{
				return true;
			}

			if (end < 0)
			{
				return false;
			}

			rest = rest[(end + 1)..];
		}
	}

	/// <summary>Finds the list of dangerous commands that applies to a device type.</summary>
	/// <param name="registry">The driver registry that describes the platforms.</param>
	/// <param name="deviceType">The device type of a request: the base key of a driver or one of its aliases.</param>
	/// <param name="list">The list of the platform, when there is one.</param>
	/// <returns><see langword="true"/> when <paramref name="deviceType"/> names a platform of the registry that holds a list; <see langword="false"/> for a device type that no driver is registered for and for a platform that has no list.</returns>
	internal static bool TryGetFor(DeviceDriverRegistry registry, string? deviceType, [NotNullWhen(true)] out DangerousCommandList? list)
	{
		list = null;
		return registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform) && platform.TryGetExtension(KEY, out list);
	}

	/// <summary>Finds every problem with the list and adds it to a list.</summary>
	/// <param name="path">The path of the list in the descriptor, for example <c>Extensions[dangerous-commands]</c>; a violation is reported at this path, or at a member below it.</param>
	/// <param name="violations">The list the problems are added to.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="violations"/> is <see langword="null"/>.</exception>
	/// <remarks>The check is pure: it reads the list and adds fixed texts that never quote a command. It does not throw for any content of the list, a <see langword="null"/> command included. A list is refused when it is empty, holds more than 1024 commands, or holds a command that is blank, longer than 1024 characters or not one line of printable text.</remarks>
	public void Validate(string path, ICollection<PlatformViolation> violations)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(violations);

		string commands = $"{path}.{nameof(Commands)}";
		if (Commands.Count == 0)
		{
			violations.Add(new PlatformViolation(commands, EMPTY_LIST_MESSAGE));
		}

		if (Commands.Count > DenyListsOptions.LIMIT)
		{
			violations.Add(new PlatformViolation(commands, TOO_MANY_MESSAGE));
		}

		for (int index = 0; index < Commands.Count; index++)
		{
			string? command = Commands[index];
			string at = $"{commands}[{index}]";
			if (string.IsNullOrWhiteSpace(command))
			{
				violations.Add(new PlatformViolation(at, BLANK_MESSAGE));
			}
			else if (command.Length > DenyListsOptions.LIMIT)
			{
				violations.Add(new PlatformViolation(at, TOO_LONG_MESSAGE));
			}
			else if (command.Any(char.IsControl))
			{
				violations.Add(new PlatformViolation(at, NOT_PRINTABLE_MESSAGE));
			}
		}
	}

	/// <summary>Determines whether another list has the same commands, in the same order, and the same verification flag.</summary>
	/// <param name="other">The other list.</param>
	/// <returns><see langword="true"/> when the commands are equal one by one, ordinally, and <see cref="Unverified"/> is equal.</returns>
	/// <remarks>The equality that a record generates compares a list by reference; attachments to a platform are collapsed when they are equal, so two lists of the same commands in separate lists must be equal.</remarks>
	public bool Equals(DangerousCommandList? other) =>
		ReferenceEquals(this, other) || (other is not null && Unverified == other.Unverified && Commands.SequenceEqual(other.Commands, StringComparer.Ordinal));

	/// <summary>Gets a hash code that agrees with <see cref="Equals(DangerousCommandList)"/>.</summary>
	/// <returns>A hash code of the flag and of the content of the list.</returns>
	public override int GetHashCode()
	{
		HashCode hash = new();
		hash.Add(Unverified);
		hash.Add(Commands.Count);
		foreach (string command in Commands)
		{
			hash.Add(command, StringComparer.Ordinal);
		}

		return hash.ToHashCode();
	}

	private bool DeniesLine(ReadOnlySpan<char> line)
	{
		ReadOnlySpan<char> text = line.TrimStart();
		foreach (string pattern in _patterns)
		{
			if (pattern.Length > 0 && StartsWithWords(text, pattern))
			{
				return true;
			}
		}

		return false;
	}

	// The text with the white space around it cut and every run of white space taken for one space; nothing for a text that is null or blank.
	private static string Normalize(string? text) => string.IsNullOrWhiteSpace(text) ? string.Empty : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

	// The pattern is normalized, so its words are single spaces apart. The command matches when it holds the words of the pattern, any run of white space for a space, and the pattern ends at the end of a word of the command.
	private static bool StartsWithWords(ReadOnlySpan<char> command, string pattern)
	{
		int at = 0;
		foreach (char expected in pattern)
		{
			if (expected == ' ')
			{
				if (at >= command.Length || !char.IsWhiteSpace(command[at]))
				{
					return false;
				}

				while (at < command.Length && char.IsWhiteSpace(command[at]))
				{
					at++;
				}

				continue;
			}

			if (at >= command.Length || char.ToUpperInvariant(command[at]) != char.ToUpperInvariant(expected))
			{
				return false;
			}

			at++;
		}

		return at == command.Length || char.IsWhiteSpace(command[at]);
	}
}
