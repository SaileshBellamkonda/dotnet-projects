// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// The fixed messages for a request for structured parsing that delivered no records.
/// </summary>
/// <remarks>
/// <para>
/// There are four situations: the parser failed, no template exists for the command, the parser reported records and gave none, and no parser is configured. Each has one constant message, so the text that
/// <see cref="CommandResult.ParseError"/> carries when the parser gave no detail is the text that <see cref="CommandOptions.ThrowOnParseError"/> raises. A message never contains the command, the platform,
/// the host name, the template name or any device output, because the exception that carries it must be safe to log. A <see cref="ParseStatus.Empty"/> outcome is a success and has no message.
/// </para>
/// </remarks>
internal static class ParseFailureText
{
	/// <summary>The message for a parser that reported a failure.</summary>
	private const string PARSER_FAILED = "Parsing the output failed inside the template engine. Send the command again without raising parsing errors to read the detail in the result.";

	/// <summary>The message for a command that has no template on the platform.</summary>
	private const string TEMPLATE_NOT_FOUND = "No template exists for this command on this platform, so the output could not be structured. Name a template explicitly or use the raw output.";

	/// <summary>The message for a template that matched but extracted no records.</summary>
	private const string NO_RECORDS = "A template matched but extracted no records, so the output probably differs from the format that template expects.";

	/// <summary>The message for a client without an output parser.</summary>
	private const string NO_PARSER = "Structured output was requested, but this client has no output parser configured.";

	/// <summary>Gets the message for a request for parsing on a client without an output parser.</summary>
	/// <returns>The fixed message.</returns>
	internal static string NoParser() => NO_PARSER;

	/// <summary>Gets the message for an outcome of a parser that delivered no records.</summary>
	/// <param name="status">The status of the outcome.</param>
	/// <returns>
	/// The fixed message of the status. <see cref="ParseStatus.Parsed"/> reaches this method only for an outcome without records, so it, and any value outside the enumeration, gets the message for a template that
	/// extracted nothing. The session does not ask for <see cref="ParseStatus.Empty"/>.
	/// </returns>
	internal static string ForStatus(ParseStatus status) => status switch
	{
		ParseStatus.Failed => PARSER_FAILED,
		ParseStatus.TemplateNotFound => TEMPLATE_NOT_FOUND,
		_ => NO_RECORDS,
	};
}
