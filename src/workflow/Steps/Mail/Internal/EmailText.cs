// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>The text form of a message, which <c>Email/MsgToText</c> returns with every sender.</summary>
internal static class EmailText
{
	private static readonly HtmlToTextOptions _options = CreateOptions();

	/// <summary>Writes the addresses, the subject and the body of a message as plain text.</summary>
	/// <param name="request">The message.</param>
	/// <returns>The text. An HTML body is converted to text.</returns>
	public static string Format(EmailNotificationDataV1 request)
	{
		StringBuilder stringBuilder = new();
		// Add sender information
		stringBuilder.AppendFormat(CultureInfo.CurrentCulture, "From: {0}\n", request.From);
		// Add recipient information
		stringBuilder.AppendFormat(CultureInfo.CurrentCulture, "To: {0}\n", string.Join(", ", request.To));
		// Add CC information if present
		if (request.Cc?.Any() == true)
		{
			stringBuilder.AppendFormat(CultureInfo.CurrentCulture, "CC: {0}\n", string.Join(", ", request.Cc));
		}
		// Add subject
		stringBuilder.AppendFormat(CultureInfo.CurrentCulture, "Subject: {0}\n", request.Subject);
		stringBuilder.AppendLine();
		// Add body, converting HTML to text if necessary
		if (!string.IsNullOrWhiteSpace(request.Body))
		{
			HtmlToTextConverter converter = new();
			string message = request.IsBodyHtml ? converter.Convert(request.Body, _options) : request.Body;
			stringBuilder.AppendLine(message);
		}

		return stringBuilder.ToString();
	}

	private static HtmlToTextOptions CreateOptions()
	{
		HtmlToTextOptions options = new()
		{
			Wordwrap = 1024,
			PreserveNewlines = false
		};
		options.P.Options.LeadingLineBreaks = 1;
		options.P.Options.TrimEmptyLines = true;
		options.P.Options.TrailingLineBreaks = 0;
		options.Hr.Options.Length = 10;
		options.Hr.Options.LeadingLineBreaks = 1;
		options.Hr.Options.TrailingLineBreaks = 0;
		options.Table.Format = "dataTable";
		return options;
	}
}
