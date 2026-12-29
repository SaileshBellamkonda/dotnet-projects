// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The names and the content of the files of a Git archive.
/// </summary>
internal static class GitArchiveFiles
{
	/// <summary>The directory of a version that holds one directory per device.</summary>
	public const string DEVICES = "devices";

	private const int READABLE_LENGTH = 32;

	/// <summary>Gives the directory of a device: a readable piece of its key, in characters that are safe everywhere, and the hash of the whole key.</summary>
	/// <remarks>Without a dot no name is a Windows device name, and without a separator or a leading dot or dash none is a path or an option.</remarks>
	public static string DeviceDirectory(string deviceKey)
	{
		string readable = string.Create(Math.Min(deviceKey.Length, READABLE_LENGTH), deviceKey, static (name, key) =>
		{
			for (int i = 0; i < name.Length; i++)
			{
				char c = key[i];
				name[i] = char.IsAsciiLetterOrDigit(c) || c == '_' || (c == '-' && i > 0) ? c : '_';
			}
		});

		return readable + "-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(deviceKey)));
	}

	/// <summary>Gives the path of the text of a history.</summary>
	public static string TextPath(string directory, ConfigSource source) => FilePath(directory, source) + ".cfg";

	/// <summary>Gives the path of the other members of a history.</summary>
	public static string MetadataPath(string directory, ConfigSource source) => FilePath(directory, source) + ".json";

	/// <summary>Writes every member of an entry but its text.</summary>
	public static byte[] WriteMetadata(ConfigArchiveEntry entry) => JsonSerializer.SerializeToUtf8Bytes(
		new GitArchiveMetadata
		{
			DeviceKey = entry.DeviceKey,
			Name = entry.Name,
			Source = entry.Source,
			DeviceType = entry.DeviceType,
			Sha256 = entry.Sha256,
			IsKeyedHash = entry.IsKeyedHash,
			CapturedAt = entry.CapturedAt,
			Actor = entry.Actor,
		},
		GitArchiveJsonContext.Default.GitArchiveMetadata);

	/// <summary>Reads what <see cref="WriteMetadata"/> wrote.</summary>
	/// <exception cref="InvalidDataException">Thrown when the content is something else.</exception>
	public static GitArchiveMetadata ReadMetadata(byte[] content)
	{
		try
		{
			return JsonSerializer.Deserialize(content, GitArchiveJsonContext.Default.GitArchiveMetadata) ?? throw Damaged();
		}
		catch (JsonException)
		{
			throw Damaged();
		}
	}

	/// <summary>Makes the failure of a repository that holds what the store did not write.</summary>
	public static InvalidDataException Damaged() => new("The repository of the configuration archive holds content that the store cannot read.");

	private static string FilePath(string directory, ConfigSource source) =>
		DEVICES + "/" + directory + "/" + (source == ConfigSource.Startup ? "startup" : "running");
}
