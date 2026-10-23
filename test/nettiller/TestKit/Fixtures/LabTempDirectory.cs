// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// A local directory that a test owns and that goes away with it: the home of a private key file, a transfer root, a session log directory.
/// </summary>
internal sealed class LabTempDirectory : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="LabTempDirectory"/> class, creating the directory.</summary>
	public LabTempDirectory()
	{
		Path = Directory.CreateTempSubdirectory("nettiller-lab-").FullName;
	}

	/// <summary>Gets the full path of the directory.</summary>
	public string Path { get; }

	/// <summary>Writes a file that only its owner can read, which is what an SSH private key file must be.</summary>
	/// <param name="name">The file name.</param>
	/// <param name="content">The text.</param>
	/// <returns>The full path of the file.</returns>
	public string WritePrivateFile(string name, string content)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(content);

		string file = System.IO.Path.Combine(Path, name);
		File.WriteAllText(file, content);
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}

		return file;
	}

	/// <summary>Reads every file of the directory (and its subdirectories) as one text.</summary>
	/// <returns>The texts of the files, one after the other.</returns>
	public string ReadAllFiles() => string.Concat(Directory.GetFiles(Path, "*", SearchOption.AllDirectories).Select(static file => File.ReadAllText(file) + "\n"));

	/// <summary>Reads the session transcripts in the directory (newline-delimited JSON files, see <c>NetTillerOptions.SessionLogDirectory</c>) as one text.</summary>
	/// <returns>The decoded text of every event of every file, in file name order and without anything between the events, so that a prompt the device sent in pieces reads as one. The JSON escapes are gone, so a character that was escaped in the file is the character itself again.</returns>
	public string ReadTranscriptText()
	{
		StringBuilder text = new();
		foreach (string file in Directory.GetFiles(Path, "*.ndjson", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
		{
			foreach (string line in File.ReadLines(file))
			{
				using JsonDocument entry = JsonDocument.Parse(line);
				if (entry.RootElement.TryGetProperty("x", out JsonElement value) && value.ValueKind == JsonValueKind.String)
				{
					_ = text.Append(value.GetString());
				}
			}

			_ = text.Append('\n');
		}

		return text.ToString();
	}

	/// <inheritdoc/>
	public void Dispose() => Directory.Delete(Path, recursive: true);
}
