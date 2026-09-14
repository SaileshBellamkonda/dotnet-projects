// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <content>The judgement of the commit options and the composition of the commit line.</content>
internal sealed partial class PaloAltoPanosDriver
{
	private const string VSYS_WORD = "vsys";

	private const string NOTHING_NAMED_MESSAGE = "A partial commit must name what it commits: a virtual system, no-vsys, or a scope to leave out.";

	private void ThrowIfRefused(PaloAltoPanosCommitOptions options)
	{
		// The parts are what every option of a partial commit adds, so they also tell whether one was set.
		bool namesPart = PartsOf(options).Count > 0;
		if (namesPart && !options.Partial)
		{
			throw new ArgumentException(PARTIAL_OPTION_WITHOUT_PARTIAL_MESSAGE, nameof(options));
		}

		if (options.Vsys is { Length: > 0 } vsys && !vsys.All(IsVsysCharacter))
		{
			throw new ArgumentException(VSYS_NAME_MESSAGE, nameof(options));
		}

		if (Descriptor.Commit.CommentProblem(options.Comment) is { } problem)
		{
			throw new ArgumentException(problem, nameof(options));
		}

		if (options.Partial && !namesPart)
		{
			throw new ArgumentException(NOTHING_NAMED_MESSAGE, nameof(options));
		}
	}

	private static bool IsVsysCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-';

	private static string LineOf(PaloAltoPanosCommitOptions options)
	{
		StringBuilder line = new(PanOsPlatform.COMMIT_COMMAND);
		if (options.Comment is { Length: > 0 } comment)
		{
			AppendWord(line, PanOsPlatform.DESCRIPTION_WORD);
			AppendWord(line, $"\"{comment}\"");
		}

		if (options.Force)
		{
			AppendWord(line, PanOsPlatform.FORCE_WORD);
		}

		if (options.Partial)
		{
			AppendWord(line, PanOsPlatform.PARTIAL_WORD);
			AppendPartialWords(line, options);
		}

		return line.ToString();
	}

	private static void AppendPartialWords(StringBuilder line, PaloAltoPanosCommitOptions options)
	{
		List<string> parts = PartsOf(options);

		// The name leads the list and takes a word in front of it. It is told by its place, because a name may read like any other word.
		int next = 0;
		if (!string.IsNullOrEmpty(options.Vsys))
		{
			AppendWord(line, VSYS_WORD);
			AppendWord(line, parts[next++]);
		}

		for (; next < parts.Count; next++)
		{
			AppendWord(line, parts[next]);
			if (parts[next] is PanOsPlatform.DEVICE_AND_NETWORK_WORD or PanOsPlatform.POLICY_AND_OBJECTS_WORD)
			{
				AppendWord(line, PanOsPlatform.CLOSING_WORD);
			}
		}
	}

	// What a partial commit names, as the platform spells it and in the order of the line.
	private static List<string> PartsOf(PaloAltoPanosCommitOptions options)
	{
		List<string> parts = [];
		if (options.Vsys is { Length: > 0 } vsys)
		{
			parts.Add(vsys);
		}

		if (options.NoVsys)
		{
			parts.Add(PanOsPlatform.NO_VSYS_WORD);
		}

		if (options.ExcludeDeviceAndNetwork)
		{
			parts.Add(PanOsPlatform.DEVICE_AND_NETWORK_WORD);
		}

		if (options.ExcludePolicyAndObjects)
		{
			parts.Add(PanOsPlatform.POLICY_AND_OBJECTS_WORD);
		}

		return parts;
	}

	// What the write gate is told about the commit beyond its comment: the parts a partial commit names, or nothing for a commit that names none. The options were judged before this is built, so a part is never named without a
	// partial commit.
	private static CommitDetail? DetailOf(PaloAltoPanosCommitOptions options)
	{
		List<string> parts = PartsOf(options);
		return parts.Count == 0 ? null : new CommitDetail { PartialScope = parts };
	}

	private static void AppendWord(StringBuilder line, string word) => _ = line.Append(' ').Append(word);
}
