// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The reference <see cref="ICommandPolicy"/>: deny and allow patterns over each command, matched on the linear-time engine.
/// </summary>
/// <remarks>
/// <para>
/// The semantics (deny wins, an empty allow list allows everything that is not denied, a non-empty one allows only what it matches), the matching rules (search anywhere, white space trimmed, case ignored by default) and the
/// rules for the patterns are those of <see cref="CommandPolicyOptions"/>. The patterns are compiled once, by <see cref="Create"/>, which refuses a pattern with fixed text that never repeats it. A decision holds a reason code
/// only, never the command or the pattern.
/// </para>
/// </remarks>
internal sealed class CommandPolicy : ICommandPolicy
{
	/// <summary>The reason code of a command that matches no allow pattern.</summary>
	internal const string NOT_ALLOWED_CODE = "policy.not-allowed";

	/// <summary>The message of a pattern that is null, empty or white space.</summary>
	internal const string BLANK_PATTERN_MESSAGE = "A command policy pattern is null, empty or white space.";

	/// <summary>The message of a pattern that is longer than <see cref="ConfigBuilderExtensions.MAX_PATTERN_LENGTH"/>; the pattern is not repeated.</summary>
	internal const string PATTERN_TOO_LONG_MESSAGE = "A command policy pattern has more than 1024 characters.";

	/// <summary>The message of a pattern that is not a regular expression; the pattern is not repeated.</summary>
	internal const string INVALID_PATTERN_MESSAGE = "A command policy pattern is not a valid regular expression.";

	/// <summary>The message of a pattern that the linear-time engine cannot run; the pattern is not repeated.</summary>
	internal const string NOT_LINEAR_TIME_MESSAGE = "A command policy pattern uses a construct that the linear-time regular expression engine cannot run. A lookaround, a back reference, an atomic group or a conditional is not allowed.";

	// The linear-time engine cannot be made to run long by a crafted command, so the timeout is a backstop: the enforcer turns the exception of a match that does run out of time into a denial.
	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(5);

	private static readonly CommandPolicyDecision _allowed = CommandPolicyDecision.Allow();

	private static readonly CommandPolicyDecision _denied = CommandPolicyDecision.Deny();

	private static readonly CommandPolicyDecision _notAllowed = CommandPolicyDecision.Deny(NOT_ALLOWED_CODE);

	private readonly Regex[] _deny;

	private readonly Regex[] _allow;

	private CommandPolicy(Regex[] deny, Regex[] allow)
	{
		_deny = deny;
		_allow = allow;
	}

	/// <summary>Creates a policy over the patterns of the options.</summary>
	/// <param name="options">The options; the lists are read once, so a later change to them changes nothing.</param>
	/// <param name="paramName">The name of the parameter that the exception names: the callback that set the options.</param>
	/// <returns>The policy.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A pattern is null, empty or white space, has more than 1024 characters, is not a
	/// regular expression, or cannot run on the linear-time engine; the message is fixed text that never repeats the
	/// pattern, and no inner exception is chained for the same reason.</exception>
	internal static CommandPolicy Create(CommandPolicyOptions options, string paramName)
	{
		ArgumentNullException.ThrowIfNull(options);

		RegexOptions flags = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | (options.IgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
		return new CommandPolicy(Compile(options.DenyPatterns, flags, paramName), Compile(options.AllowPatterns, flags, paramName));
	}

	/// <inheritdoc/>
	public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(commands);

		for (int index = 0; index < commands.Count; index++)
		{
			string command = commands[index];
			ArgumentNullException.ThrowIfNull(command);

			ReadOnlySpan<char> text = command.AsSpan().Trim();
			if (Matches(_deny, text))
			{
				return _denied;
			}

			if (_allow.Length > 0 && !Matches(_allow, text))
			{
				return _notAllowed;
			}
		}

		return _allowed;
	}

	private static bool Matches(Regex[] patterns, ReadOnlySpan<char> text)
	{
		foreach (Regex pattern in patterns)
		{
			if (pattern.IsMatch(text))
			{
				return true;
			}
		}

		return false;
	}

	private static Regex[] Compile(List<string> patterns, RegexOptions flags, string paramName)
	{
		Regex[] compiled = new Regex[patterns.Count];
		for (int index = 0; index < compiled.Length; index++)
		{
			string? pattern = patterns[index];
			if (string.IsNullOrWhiteSpace(pattern))
			{
				throw new ArgumentException(BLANK_PATTERN_MESSAGE, paramName);
			}

			if (pattern.Length > ConfigBuilderExtensions.MAX_PATTERN_LENGTH)
			{
				throw new ArgumentException(PATTERN_TOO_LONG_MESSAGE, paramName);
			}

			compiled[index] = Build(pattern, flags, paramName);
		}

		return compiled;
	}

	private static Regex Build(string pattern, RegexOptions flags, string paramName)
	{
		try
		{
			return new Regex(pattern, flags, _matchTimeout);
		}
		catch (NotSupportedException)
		{
			// The linear-time engine refuses a construct that only backtracking can run; there is no fallback to that engine.
			throw new ArgumentException(NOT_LINEAR_TIME_MESSAGE, paramName);
		}
		catch (ArgumentException)
		{
			// The parser's exception quotes the pattern, so it is neither chained nor repeated.
			throw new ArgumentException(INVALID_PATTERN_MESSAGE, paramName);
		}
	}
}
