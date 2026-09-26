// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Reads the action of a legacy rule line, the text after its arrow, and translates it into TextExtract actions.
/// </summary>
/// <remarks>
/// <para>
/// The grammar is <c>Next | Continue</c> optionally followed by <c>.Record</c>, <c>.NoRecord</c>, <c>.Clear</c> or
/// <c>.Clearall</c> and optionally by a state; a record operation optionally followed by a state; a state alone; or
/// <c>Error</c> with an optional message. The state <c>End</c> is <c>stop</c> and the state <c>EOF</c> is
/// <c>finish</c>. The words are case-sensitive.
/// </para>
/// <para>
/// The word <c>Error</c> is the abort keyword only as the first word of the action. Anywhere else it is not a state
/// name: <c>Record Error</c>, <c>Next Error</c>, <c>Continue Error</c>, <c>Error.Record</c> and <c>Record.Error</c> are
/// all unreadable actions, while <c>Error Record</c> aborts with the message <c>Record</c>.
/// </para>
/// </remarks>
internal static class LegacyActionParser
{
	private const string CONTINUE = "Continue";
	private const string NEXT = "Next";
	private const string ERROR = "Error";
	private const string END = "End";
	private const string END_OF_FILE = "EOF";

	/// <summary>
	/// Translates the action text of a rule line.
	/// </summary>
	/// <param name="text">The text after the arrow, trimmed; empty for a rule without action.</param>
	/// <returns>The TextExtract actions, or the code of the failure.</returns>
	internal static LegacyAction Parse(string text)
	{
		if (text.Length == 0)
		{
			return LegacyAction.Success([]);
		}

		if (text.StartsWith(ERROR, StringComparison.Ordinal) && (text.Length == ERROR.Length || LegacyText.IsBlank(text[ERROR.Length])))
		{
			return ParseError(text.Substring(ERROR.Length).Trim(' ', '\t'));
		}

		List<string> words = SplitWords(text);
		if (words.Count == 0)
		{
			return LegacyAction.Success([]);
		}

		if (words.Count > 2)
		{
			return LegacyAction.Failure(ImportDiagnosticCodes.TX3024);
		}

		string? lineOperation = null;
		string? recordOperation = null;
		string? state = null;
		string first = words[0];
		int dot = first.IndexOf('.', StringComparison.Ordinal);
		if (dot >= 0)
		{
			lineOperation = first.Substring(0, dot);
			recordOperation = first.Substring(dot + 1);
			if (!IsLineOperation(lineOperation) || !IsRecordOperation(recordOperation))
			{
				return LegacyAction.Failure(ImportDiagnosticCodes.TX3024);
			}
		}
		else if (IsLineOperation(first))
		{
			lineOperation = first;
		}
		else if (IsRecordOperation(first))
		{
			recordOperation = first;
		}
		else if (LegacyText.IsWord(first) && words.Count == 1)
		{
			state = first;
		}
		else
		{
			return LegacyAction.Failure(ImportDiagnosticCodes.TX3024);
		}

		if (words.Count == 2)
		{
			// The word Error after the first word is never a state name; this check precedes the one for Continue.
			if (words[1] == ERROR || !LegacyText.IsWord(words[1]))
			{
				return LegacyAction.Failure(ImportDiagnosticCodes.TX3024);
			}

			state = words[1];
		}

		if (lineOperation == CONTINUE && state is not null)
		{
			return LegacyAction.Failure(ImportDiagnosticCodes.TX3028);
		}

		return LegacyAction.Success(Build(lineOperation, recordOperation, state));
	}

	private static List<string> Build(string? lineOperation, string? recordOperation, string? state)
	{
		List<string> actions = [];
		switch (recordOperation)
		{
			case "Record":
				actions.Add("emit");
				break;
			case "Clear":
				actions.Add("reset");
				break;
			case "Clearall":
				actions.Add("reset-all");
				break;
			default:
				// NoRecord, and no record operation at all, have no effect.
				break;
		}

		if (lineOperation == CONTINUE)
		{
			actions.Add("fall-through");
		}
		else if (state == END)
		{
			actions.Add("stop");
		}
		else if (state == END_OF_FILE)
		{
			actions.Add("finish");
		}
		else if (state is not null)
		{
			actions.Add("goto " + state);
		}

		return actions;
	}

	private static LegacyAction ParseError(string message)
	{
		if (message.Length == 0)
		{
			return LegacyAction.Success(["abort"]);
		}

		if (message[0] == '"')
		{
			bool quoted = message.Length >= 2 && message[^1] == '"';
			string inner = quoted ? message.Substring(1, message.Length - 2) : string.Empty;
			if (!quoted || inner.Contains('"', StringComparison.Ordinal))
			{
				return LegacyAction.Failure(ImportDiagnosticCodes.TX3024);
			}

			return LegacyAction.Success([inner.Length == 0 ? "abort" : "abort " + LegacyLiteral.Text(inner)]);
		}

		return LegacyText.IsWord(message)
			? LegacyAction.Success(["abort " + LegacyLiteral.Text(message)])
			: LegacyAction.Failure(ImportDiagnosticCodes.TX3024);
	}

	private static bool IsLineOperation(string word) => word is NEXT or CONTINUE;

	private static bool IsRecordOperation(string word) => word is "Record" or "NoRecord" or "Clear" or "Clearall";

	private static List<string> SplitWords(string text)
	{
		List<string> words = [];
		int index = 0;
		while (index < text.Length)
		{
			while (index < text.Length && LegacyText.IsBlank(text[index]))
			{
				index++;
			}

			int start = index;
			while (index < text.Length && !LegacyText.IsBlank(text[index]))
			{
				index++;
			}

			if (index > start)
			{
				words.Add(text.Substring(start, index - start));
			}
		}

		return words;
	}
}
