// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.AgentDotNet.Execution.Init;

/// <summary>
/// The text of a file with the byte order mark and the line ending it was written with.
/// </summary>
internal sealed record TextFile(string Text, Encoding Encoding)
{
	public string NewLine => Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

	public static async Task<TextFile> ReadAsync(string path, CancellationToken cancellationToken = default)
	{
		byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
		Encoding encoding = bytes switch
		{
			[0xEF, 0xBB, 0xBF, ..] => new UTF8Encoding(true, true),
			[0xFF, 0xFE, ..] => new UnicodeEncoding(false, true, true),
			[0xFE, 0xFF, ..] => new UnicodeEncoding(true, true, true),
			_ => new UTF8Encoding(false, true),
		};

		// A file in another code page throws here and is left alone.
		string text = encoding.GetString(bytes.AsSpan(encoding.Preamble.Length));
		return new TextFile(text, encoding);
	}

	public byte[] ToBytes() => [.. Encoding.Preamble, .. Encoding.GetBytes(Text)];
}
