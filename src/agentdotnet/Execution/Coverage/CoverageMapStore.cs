// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Keeps the maps below <c>obj/agentdotnet</c> of the workspace, one for each test project and configuration.
/// </summary>
/// <param name="root">The workspace root.</param>
internal sealed class CoverageMapStore(string root)
{
	private readonly string _folder = Path.Join(root, "obj", "agentdotnet");

	/// <summary>
	/// Reads a map, or <see langword="null"/> when there is none or it cannot be read.
	/// </summary>
	public CoverageMap? Load(string project, string configuration)
	{
		string path = MapPath(project, configuration);
		if (!File.Exists(path))
		{
			return null;
		}

		try
		{
			CoverageMap? map = JsonSerializer.Deserialize(File.ReadAllBytes(path), CoverageJsonContext.Default.CoverageMap);
			return map?.Version == CoverageMap.CURRENT_VERSION ? map : null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
		{
			return null;
		}
	}

	public void Save(string project, string configuration, CoverageMap map)
	{
		string path = MapPath(project, configuration);
		_ = PrepareFolder(root);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		string temporary = path + ".tmp";
		File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(map, CoverageJsonContext.Default.CoverageMap));
		File.Move(temporary, path, true);
	}

	public void Delete(string project, string configuration)
	{
		string path = MapPath(project, configuration);
		if (File.Exists(path))
		{
			File.Delete(path);
		}
	}

	private string MapPath(string project, string configuration)
	{
		string name = Path.GetRelativePath(root, project).Replace('\\', '/');
		string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name + "\n" + configuration)))[..16];
		return Path.Join(_folder, "coverage", $"{Path.GetFileNameWithoutExtension(project)}-{key}.json");
	}

	/// <summary>
	/// Makes the folder of the tool below <c>obj</c> of the workspace. It ignores itself, so that a map or a lock is never a
	/// change of a workspace that does not ignore obj.
	/// </summary>
	/// <returns>The folder path.</returns>
	public static string PrepareFolder(string root)
	{
		string folder = Path.Join(root, "obj", "agentdotnet");
		Directory.CreateDirectory(folder);
		string ignore = Path.Join(folder, ".gitignore");
		if (!File.Exists(ignore))
		{
			try
			{
				File.WriteAllText(ignore, "*\n");
			}
			catch (IOException) when (File.Exists(ignore))
			{
				// Another command is writing the same text.
			}
		}

		return folder;
	}
}
