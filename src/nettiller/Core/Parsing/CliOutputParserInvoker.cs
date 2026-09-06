// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Calls an <see cref="ICliOutputParser"/> the way a session does, for the session and for the structured adapter alike.
/// </summary>
/// <remarks>
/// <para>
/// One rule lives here so that the records of <see cref="CommandResult.Parsed"/> and the document of the structured chain never differ: a device type has an ordered list of template platforms
/// (<see cref="DeviceDriver.GetTemplatePlatforms(string)"/>), and the parser is asked for them one after the other until one gives records. A template that was named is asked for alone.
/// An <see cref="ParseStatus.Empty"/> answer gives no records, so the next platform is asked after it too; it is the answer when no platform gives records.
/// </para>
/// </remarks>
internal static class CliOutputParserInvoker
{
	/// <summary>Parses output with a CLI parser, asking for the template platforms of a device type in order.</summary>
	/// <param name="parser">The parser.</param>
	/// <param name="platforms">The template platform names in the order they are asked; the first one is asked with the template name.</param>
	/// <param name="command">The command whose output is parsed.</param>
	/// <param name="rawOutput">The sanitized output.</param>
	/// <param name="hostname">The device host name, or <see langword="null"/>.</param>
	/// <param name="templateName">An explicit template name, or <see langword="null"/>, empty or white space for none.</param>
	/// <param name="cancellationToken">A token that every attempt gets and that is observed before each further platform.</param>
	/// <returns>
	/// The outcome of the first attempt that holds records; when none does, the first <see cref="ParseStatus.Empty"/> outcome, and without one the outcome of the last attempt; a missing template when
	/// <paramref name="platforms"/> is empty. A named template makes one attempt.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before a further platform was asked, or the parser observed its cancellation.</exception>
	internal static ParseOutcome TryParse(ICliOutputParser parser, IReadOnlyList<string> platforms, string command, string rawOutput, string? hostname, string? templateName, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(parser);
		ArgumentNullException.ThrowIfNull(platforms);

		if (platforms.Count == 0)
		{
			return new ParseOutcome(ParseStatus.TemplateNotFound, []);
		}

		ParseOutcome outcome = parser.TryParse(platforms[0], command, rawOutput, hostname, templateName, cancellationToken);
		if (!string.IsNullOrWhiteSpace(templateName))
		{
			return outcome;
		}

		// Every outcome without records moves on to the next platform, a failed and an empty one included. When none gives records, the first empty outcome is the one reported,
		// because a template that fits the output says more than a later platform that has none; without one, the last outcome is.
		ParseOutcome? empty = null;
		for (int index = 1; index < platforms.Count && !IsStructured(outcome); index++)
		{
			if (outcome.Status == ParseStatus.Empty)
			{
				empty ??= outcome;
			}

			// A parser need not observe the token, so a cancelled caller is not made to wait for the further platforms.
			cancellationToken.ThrowIfCancellationRequested();
			outcome = parser.TryParse(platforms[index], command, rawOutput, hostname, null, cancellationToken);
		}

		return IsStructured(outcome) ? outcome : empty ?? outcome;
	}

	/// <summary>Tells whether an outcome holds records.</summary>
	/// <param name="outcome">The outcome.</param>
	/// <returns>
	/// <see langword="true"/> when the status is <see cref="ParseStatus.Parsed"/> and there is at least one record; a parsed outcome without records counts as a failure, and an
	/// <see cref="ParseStatus.Empty"/> one as a success without records.
	/// </returns>
	internal static bool IsStructured(ParseOutcome outcome) =>
		outcome.Status == ParseStatus.Parsed && outcome.Records.Count > 0;
}
