// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Reads the command line of the <c>lint</c> command: its paths and the options <c>--catalog</c> and <c>--max-warnings</c>.
/// </summary>
/// <remarks>
/// <para>
/// The grammar is <c>lint (&lt;path&gt;... | --catalog &lt;dir&gt; [&lt;path&gt;...]) [--max-warnings &lt;code&gt;=&lt;count&gt;]...</c>.
/// The options may stand anywhere after the command; <c>--catalog</c> at most once, <c>--max-warnings</c> for several codes. An option
/// takes the next argument as its value, unless that argument is missing or starts with <c>--</c>. An argument that starts with
/// <c>-</c> and is not an option is an unknown option; a lone <c>-</c> is an ordinary argument, a path. The value of
/// <c>--max-warnings</c> is split at its first <c>=</c>: the code is <c>TX</c> and four digits and is known to
/// <see cref="DiagnosticCodes.GetName(string)"/>, so that a misspelled code is a usage error and never a ceiling that quietly
/// never applies; the count is decimal digits only and fits a 32-bit integer.
/// </para>
/// </remarks>
internal static class LintArgumentsParser
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	internal const string COMMAND = "lint";

	/// <summary>
	/// The synopsis of the command, shown with a usage error of the command line.
	/// </summary>
	internal const string SYNOPSIS = "lint (<path>... | --catalog <dir> [<path>...]) [--max-warnings <code>=<count>]...";

	private const string CATALOG_OPTION = "--catalog";

	private const string MAX_WARNINGS_OPTION = "--max-warnings";

	private const string OPTION_MARK = "--";

	private const string CODE_PREFIX = "TX";

	private const int CODE_DIGITS = 4;

	/// <summary>
	/// Reads the command line.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="COMMAND"/>.</param>
	/// <param name="arguments">The arguments of the command when the command line is valid; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when the command line is not valid; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the command line is valid.</returns>
	/// <remarks>
	/// The command line is not valid for an unknown option, an option without its value, <c>--catalog</c> given twice, a ceiling that
	/// is not <c>&lt;code&gt;=&lt;count&gt;</c>, a code given twice, an unknown code and, without <c>--catalog</c>, a missing path.
	/// Nothing is checked against the file system here.
	/// </remarks>
	internal static bool TryParse(
		IReadOnlyList<string> args,
		[NotNullWhen(true)] out LintArguments? arguments,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(args);

		arguments = null;

		List<string> paths = [];
		List<LintCeiling> ceilings = [];
		string? catalog = null;

		for (int i = 1; i < args.Count; i++)
		{
			string argument = args[i];

			if (string.Equals(argument, MAX_WARNINGS_OPTION, StringComparison.Ordinal))
			{
				if ((i + 1) >= args.Count || args[i + 1].StartsWith(OPTION_MARK, StringComparison.Ordinal))
				{
					error = "option '" + argument + "' needs a value";
					return false;
				}

				i++;
				if (!TryParseCeiling(args[i], ceilings, out LintCeiling? ceiling, out error))
				{
					return false;
				}

				ceilings.Add(ceiling);
			}
			else if (string.Equals(argument, CATALOG_OPTION, StringComparison.Ordinal))
			{
				if (catalog is not null)
				{
					error = "option '" + argument + "' is given more than once";
					return false;
				}

				if ((i + 1) >= args.Count || args[i + 1].StartsWith(OPTION_MARK, StringComparison.Ordinal))
				{
					error = "option '" + argument + "' needs a value";
					return false;
				}

				catalog = args[++i];
			}
			else if (argument.Length > 1 && argument[0] == '-')
			{
				error = "unknown option '" + argument + "'";
				return false;
			}
			else
			{
				paths.Add(argument);
			}
		}

		if (paths.Count == 0 && catalog is null)
		{
			error = "missing path; usage: " + SYNOPSIS;
			return false;
		}

		arguments = new LintArguments { Paths = paths, Ceilings = ceilings, CatalogDirectory = catalog };
		error = null;
		return true;
	}

	private static bool TryParseCeiling(
		string value,
		List<LintCeiling> earlier,
		[NotNullWhen(true)] out LintCeiling? ceiling,
		[NotNullWhen(false)] out string? error)
	{
		ceiling = null;

		int separator = value.IndexOf('=', StringComparison.Ordinal);
		if (separator < 0)
		{
			error = "the value '" + value + "' of option '" + MAX_WARNINGS_OPTION + "' is not of the form <code>=<count>";
			return false;
		}

		string code = value[..separator];
		string count = value[(separator + 1)..];

		if (!IsCodeShape(code))
		{
			error = "the code '" + code + "' of option '" + MAX_WARNINGS_OPTION + "' is not '" + CODE_PREFIX + "' and four digits";
			return false;
		}

		if (DiagnosticCodes.GetName(code) is null)
		{
			error = "the code '" + code + "' of option '" + MAX_WARNINGS_OPTION + "' is not a diagnostic code of the engine";
			return false;
		}

		if (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out int maximum))
		{
			error = "the count '" + count + "' of option '" + MAX_WARNINGS_OPTION + "' is not a number from 0 to " + int.MaxValue.ToString(CultureInfo.InvariantCulture);
			return false;
		}

		foreach (LintCeiling other in earlier)
		{
			if (string.Equals(other.Code, code, StringComparison.Ordinal))
			{
				error = "option '" + MAX_WARNINGS_OPTION + "' is given more than once for '" + code + "'";
				return false;
			}
		}

		ceiling = new LintCeiling { Code = code, Maximum = maximum };
		error = null;
		return true;
	}

	private static bool IsCodeShape(string code)
	{
		if (code.Length != CODE_PREFIX.Length + CODE_DIGITS || !code.StartsWith(CODE_PREFIX, StringComparison.Ordinal))
		{
			return false;
		}

		for (int i = CODE_PREFIX.Length; i < code.Length; i++)
		{
			if (!char.IsAsciiDigit(code[i]))
			{
				return false;
			}
		}

		return true;
	}
}
