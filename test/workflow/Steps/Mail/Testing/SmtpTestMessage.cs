// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>One message the <see cref="SmtpTestServer"/> received: its envelope and its data.</summary>
/// <param name="Sender">The address of <c>MAIL FROM</c>.</param>
/// <param name="Recipients">The accepted addresses of <c>RCPT TO</c>, in the order they were sent.</param>
/// <param name="DataLines">The lines of the message, headers first.</param>
internal sealed record SmtpTestMessage(string Sender, IReadOnlyList<string> Recipients, IReadOnlyList<string> DataLines)
{
	/// <summary>Gets the whole data as one text, headers and parts as they were sent.</summary>
	public string Raw => string.Join("\r\n", DataLines);

	/// <summary>Reads the data as a MIME message.</summary>
	public MimeTestPart Content => MimeTestPart.Parse(DataLines);
}

/// <summary>
/// A MIME entity read from the data of a message: enough of RFC 2045 and RFC 2046 to compare what two different mail
/// libraries write (nested multipart bodies, and the base64 and quoted-printable transfer encodings).
/// </summary>
internal sealed class MimeTestPart
{
	private readonly List<(string Name, string Value)> _headers = [];
	private readonly List<string> _bodyLines = [];
	private readonly List<MimeTestPart> _parts = [];

	/// <summary>Gets the media type, such as <c>text/plain</c>, as it was written.</summary>
	public string MediaType => Header("Content-Type")?.Split(';')[0].Trim() ?? "text/plain";

	/// <summary>Gets the file name of an attachment, or <see langword="null"/> for a part that is none.</summary>
	public string? AttachmentName => Header("Content-Disposition") is { } disposition && disposition.TrimStart().StartsWith("attachment", StringComparison.OrdinalIgnoreCase)
		? Parameter(disposition, "filename") ?? Parameter(Header("Content-Type") ?? string.Empty, "name")
		: null;

	/// <summary>Gets this part and every part below it.</summary>
	public IEnumerable<MimeTestPart> SelfAndDescendants => _parts.SelectMany(static part => part.SelfAndDescendants).Prepend(this);

	/// <summary>Gets the parts that are attachments.</summary>
	public MimeTestPart[] Attachments => [.. SelfAndDescendants.Where(static part => part.AttachmentName is not null)];

	/// <summary>Gets the first text part that is not an attachment.</summary>
	public MimeTestPart TextBody => SelfAndDescendants.First(static part => part.AttachmentName is null && part.MediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase));

	/// <summary>Gets the value of a header, unfolded, or <see langword="null"/> when the part has none.</summary>
	public string? Header(string name)
		=> _headers.FirstOrDefault(header => header.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

	/// <summary>Gets the content with the transfer encoding removed.</summary>
	public byte[] Decode()
	{
		string encoding = Header("Content-Transfer-Encoding")?.Trim() ?? "7bit";
		if (encoding.Equals("base64", StringComparison.OrdinalIgnoreCase))
		{
			return Convert.FromBase64String(string.Concat(_bodyLines));
		}

		string body = string.Join("\r\n", _bodyLines);
		return encoding.Equals("quoted-printable", StringComparison.OrdinalIgnoreCase) ? DecodeQuotedPrintable(body) : Encoding.Latin1.GetBytes(body);
	}

	/// <summary>Gets the decoded content as text, without trailing line breaks.</summary>
	public string Text => Encoding.UTF8.GetString(Decode()).TrimEnd('\r', '\n');

	public static MimeTestPart Parse(IReadOnlyList<string> lines)
	{
		MimeTestPart part = new();
		int index = 0;
		for (; index < lines.Count && lines[index].Length > 0; index++)
		{
			if (char.IsWhiteSpace(lines[index][0]) && part._headers.Count > 0)
			{
				(string name, string value) = part._headers[^1];
				part._headers[^1] = (name, $"{value} {lines[index].Trim()}");
				continue;
			}

			int colon = lines[index].IndexOf(':', StringComparison.Ordinal);
			part._headers.Add((lines[index][..colon], lines[index][(colon + 1)..].Trim()));
		}

		List<string> body = [.. lines.Skip(index + 1)];
		string contentType = part.Header("Content-Type") ?? string.Empty;
		if (!part.MediaType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) || Parameter(contentType, "boundary") is not { } boundary)
		{
			part._bodyLines.AddRange(body);
			return part;
		}

		List<string>? current = null;
		foreach (string line in body)
		{
			if (line == $"--{boundary}" || line == $"--{boundary}--")
			{
				if (current is not null)
				{
					part._parts.Add(Parse(current));
				}

				current = line.Length == boundary.Length + 2 ? [] : null;
			}
			else
			{
				current?.Add(line);
			}
		}

		return part;
	}

	private static string? Parameter(string header, string name)
		=> header.Split(';')
			.Skip(1)
			.Select(static pair => pair.Split('=', 2))
			// RFC 2231 marks an encoded value with "*"
			.Where(pair => pair.Length == 2 && pair[0].Trim().TrimEnd('*').Equals(name, StringComparison.OrdinalIgnoreCase))
			.Select(static pair => pair[1].Trim().Trim('"'))
			.FirstOrDefault();

	private static byte[] DecodeQuotedPrintable(string body)
	{
		List<byte> bytes = [];
		for (int index = 0; index < body.Length; index++)
		{
			if (body[index] != '=')
			{
				bytes.Add((byte)body[index]);
			}
			else if (body.AsSpan(index + 1).StartsWith("\r\n", StringComparison.Ordinal))
			{
				index += 2;
			}
			else if (index + 2 < body.Length)
			{
				bytes.Add(byte.Parse(body.AsSpan(index + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
				index += 2;
			}
		}

		return [.. bytes];
	}
}
