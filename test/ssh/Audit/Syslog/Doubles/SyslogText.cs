// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Audit.Syslog.Tests.Doubles;

/// <summary>
/// A syslog message taken apart as a collector would, written from the message format alone.
/// </summary>
internal sealed record SyslogText
{
	public required string PriorityAndVersion { get; init; }

	public required string Timestamp { get; init; }

	public required string HostName { get; init; }

	public required string ApplicationName { get; init; }

	public required string ProcessId { get; init; }

	public required string MessageId { get; init; }

	/// <summary>Gets the structured data elements in the order written.</summary>
	public required IReadOnlyList<(string Id, IReadOnlyDictionary<string, string> Parameters)> Elements { get; init; }

	/// <summary>Gets the message part, byte order mark included.</summary>
	public required byte[] Message { get; init; }

	public IReadOnlyDictionary<string, string> this[string id] => Assert.Single(Elements, element => element.Id == id).Parameters;

	public static SyslogText Parse(ReadOnlySpan<byte> bytes)
	{
		int position = 0;
		string[] header = new string[6];

		for (int field = 0; field < header.Length; field++)
		{
			int length = bytes[position..].IndexOf((byte)' ');
			Assert.True(length > 0, "A header field is missing or empty.");
			header[field] = Encoding.UTF8.GetString(bytes.Slice(position, length));
			position += length + 1;
		}

		List<(string, IReadOnlyDictionary<string, string>)> elements = [];

		while (position < bytes.Length && bytes[position] == '[')
		{
			int start = ++position;

			while (bytes[position] is not (byte)' ' and not (byte)']')
			{
				position++;
			}

			string id = Encoding.ASCII.GetString(bytes[start..position]);
			Dictionary<string, string> parameters = new(StringComparer.Ordinal);

			while (bytes[position] == ' ')
			{
				start = ++position;
				position += bytes[position..].IndexOf((byte)'=');
				string name = Encoding.ASCII.GetString(bytes[start..position]);
				Assert.Equal((byte)'"', bytes[++position]);
				List<byte> value = [];

				for (position++; bytes[position] != '"'; position++)
				{
					if (bytes[position] == '\\' && bytes[position + 1] is (byte)'"' or (byte)'\\' or (byte)']')
					{
						position++;
					}
					else
					{
						Assert.NotEqual((byte)']', bytes[position]);
					}

					value.Add(bytes[position]);
				}

				position++;
				parameters.Add(name, new UTF8Encoding(false, true).GetString([.. value]));
			}

			Assert.Equal((byte)']', bytes[position++]);
			elements.Add((id, parameters));
		}

		if (position < bytes.Length)
		{
			Assert.Equal((byte)' ', bytes[position++]);
		}

		return new SyslogText
		{
			PriorityAndVersion = header[0],
			Timestamp = header[1],
			HostName = header[2],
			ApplicationName = header[3],
			ProcessId = header[4],
			MessageId = header[5],
			Elements = elements,
			Message = bytes[position..].ToArray(),
		};
	}
}
