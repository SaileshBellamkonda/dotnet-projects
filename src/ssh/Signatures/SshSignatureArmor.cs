// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Signatures;

/// <summary>Writes and reads the text around a signature blob.</summary>
/// <remarks>Specification: draft-ietf-sshm-sshsig-format-00 section 3.</remarks>
internal static class SshSignatureArmor
{
	private const string HEADER = "-----BEGIN SSH SIGNATURE-----";
	private const string FOOTER = "-----END SSH SIGNATURE-----";
	private const int LINE_LENGTH = 76;

	// Far above what any key and signature take, so that a hostile file costs little.
	// Gap EXP-G45.
	private const int MAXIMUM_LENGTH = 256 * 1024;

	private static readonly SearchValues<char> _base64 =
		SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/=");

	// Gap EXP-G16.
	public static string Write(ReadOnlySpan<byte> blob)
	{
		string body = Convert.ToBase64String(blob);
		StringBuilder text = new(HEADER + "\n");

		for (int offset = 0; offset < body.Length; offset += LINE_LENGTH)
		{
			_ = text.Append(body, offset, Math.Min(LINE_LENGTH, body.Length - offset)).Append('\n');
		}

		return text.Append(FOOTER).Append('\n').ToString();
	}

	// The file starts with the header, the lines between hold base64 only, and nothing after the footer is read.
	public static byte[] Read(string file)
	{
		if (file.Length > MAXIMUM_LENGTH)
		{
			throw Damaged("The signature file is too large.");
		}

		ReadOnlySpan<char> rest = file;

		if (!NextLine(ref rest, out ReadOnlySpan<char> line) || !line.SequenceEqual(HEADER))
		{
			throw Damaged("The file does not start as a signature file does.");
		}

		StringBuilder body = new(file.Length);

		while (NextLine(ref rest, out line))
		{
			// Gap EXP-G24.
			if (line.StartsWith(FOOTER, StringComparison.Ordinal))
			{
				return Decode(body.ToString());
			}

			if (line.IsEmpty || line.ContainsAnyExcept(_base64))
			{
				throw Damaged("A line of the signature is not base64.");
			}

			_ = body.Append(line);
		}

		throw Damaged("The signature has no end.");
	}

	private static SshSignatureFileException Damaged(string message) => new(message) { Failure = SshSignatureFileFailure.Malformed };

	private static byte[] Decode(string body)
	{
		try
		{
			return Convert.FromBase64String(body);
		}
		catch (FormatException exception)
		{
			throw new SshSignatureFileException("The signature is not base64.", exception) { Failure = SshSignatureFileFailure.Malformed };
		}
	}

	// A line ends with LF, or with CR LF where the file was carried as text.
	// Gap EXP-G17.
	private static bool NextLine(ref ReadOnlySpan<char> rest, out ReadOnlySpan<char> line)
	{
		line = rest;

		if (rest.IsEmpty)
		{
			return false;
		}

		int end = rest.IndexOf('\n');

		if (end < 0)
		{
			rest = default;

			return true;
		}

		line = rest[..end];
		rest = rest[(end + 1)..];

		if (line.EndsWith("\r", StringComparison.Ordinal))
		{
			line = line[..^1];
		}

		return true;
	}
}
