// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// A scripted Cisco IOS device with a file system: it answers <c>dir</c>, <c>verify /md5</c>, and <c>delete /force</c> like IOS XE does and
/// reads its files from a table that a fake file transfer provider updates.
/// </summary>
/// <param name="privileged">Whether the login lands in privileged mode.</param>
[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms", Justification = "The fake device computes MD5 because Cisco 'verify /md5' does; it is a test double.")]
internal sealed class CiscoIosFileDevice(bool privileged = true)
{
	private readonly CiscoIosScript _script = new("router", startPrivileged: privileged);

	/// <summary>Gets the file system name.</summary>
	public string FileSystem { get; } = "flash:";

	/// <summary>Gets or sets the free space printed by <c>dir</c>.</summary>
	public string FreeSpaceText { get; set; } = "1200000000 bytes free";

	/// <summary>Gets or sets the text printed instead of the usual report of a missing file in the answer to <c>dir</c> of a file, or <see langword="null"/> for the usual report (the report with the reason in brackets).</summary>
	public string? MissingFileReply { get; set; }

	/// <summary>Gets the files by name.</summary>
	public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets digests to print instead of the real MD5, by file name (to simulate corruption or garbage).</summary>
	public Dictionary<string, string> HashOverrides { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets text that is printed before the digest by <c>verify /md5</c> (some IOS versions print progress dots).</summary>
	public string HashPreamble { get; set; } = string.Empty;

	/// <summary>Gets the commands the device received, in order.</summary>
	public List<string> Commands { get; } = [];

	/// <summary>Gets the underlying IOS script (for configuration assertions).</summary>
	public CiscoIosScript Script => _script;

	/// <summary>Gets the lower-case MD5 of content, as IOS prints it.</summary>
	/// <param name="content">The content.</param>
	/// <returns>The digest.</returns>
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "IOS prints digests in lower case; the fake device must do the same to prove the comparison ignores case.")]
	public static string Md5Of(byte[] content) => Convert.ToHexString(MD5.HashData(content)).ToLowerInvariant();

	/// <summary>Creates the transport that plays this device.</summary>
	/// <param name="time">The fake clock.</param>
	/// <returns>The transport.</returns>
	public ScriptedDeviceTransport Attach(ManualTimeProvider time)
	{
		ScriptedDeviceTransport transport = _script.Attach(time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = data =>
		{
			string line = data.TrimEnd('\r', '\n');
			IReadOnlyList<ScriptChunk>? answer = Answer(line);
			if (answer is not null)
			{
				Commands.Add(line);
				return answer;
			}

			return inner(data);
		};
		return transport;
	}

	private IReadOnlyList<ScriptChunk>? Answer(string line)
	{
		string echo = line + "\r\n";
		string prompt = _script.Prompt;
		if (line == "dir" || line == $"dir {FileSystem}")
		{
			return Say(echo + Listing($"{FileSystem}/", Files.Keys) + prompt);
		}

		string filePrefix = $"dir {FileSystem}/";
		if (line.StartsWith(filePrefix, StringComparison.Ordinal))
		{
			string name = line[filePrefix.Length..];
			return Files.TryGetValue(name, out byte[]? content)
				? Say(echo + $"Directory of {FileSystem}/{name}\r\n\r\n   14  -rw-  {content.Length,10}  Jan  1 2024 00:00:00 +00:00  {name}\r\n\r\n1651507200 bytes total ({FreeSpaceText})\r\n" + prompt)
				: Say(echo + (MissingFileReply ?? $"%Error opening {FileSystem}/{name} (No such file or directory)") + "\r\n" + prompt);
		}

		string deletePrefix = $"delete /force {FileSystem}/";
		if (line.StartsWith(deletePrefix, StringComparison.Ordinal))
		{
			string name = line[deletePrefix.Length..];
			return Files.Remove(name)
				? Say(echo + prompt)
				: Say(echo + $"%Error deleting {FileSystem}/{name} (No such file or directory)\r\n" + prompt);
		}

		string hashPrefix = $"verify /md5 {FileSystem}/";
		if (line.StartsWith(hashPrefix, StringComparison.Ordinal))
		{
			string name = line[hashPrefix.Length..];
			if (!Files.TryGetValue(name, out byte[]? content))
			{
				return Say(echo + $"%Error verifying {FileSystem}/{name}\r\n" + prompt);
			}

			string digest = HashOverrides.TryGetValue(name, out string? overridden) ? overridden : Md5Of(content);
			return Say(echo + HashPreamble + $"verify /md5 ({FileSystem}/{name}) = {digest}\r\n" + prompt);
		}

		return null;
	}

	private string Listing(string directory, IEnumerable<string> names)
	{
		StringBuilder builder = new();
		builder.Append(CultureInfo.InvariantCulture, $"Directory of {directory}\r\n\r\n");
		int index = 1;
		foreach (string name in names)
		{
			builder.Append(CultureInfo.InvariantCulture, $"{index++,5}  -rw-  {Files[name].Length,10}  Jan  1 2024 00:00:00 +00:00  {name}\r\n");
		}

		builder.Append(CultureInfo.InvariantCulture, $"\r\n1651507200 bytes total ({FreeSpaceText})\r\n");
		return builder.ToString();
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];
}
