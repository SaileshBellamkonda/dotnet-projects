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
		Prepare(Path.GetDirectoryName(path)!);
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

	/// <summary>
	/// Takes the lock of the build outputs. A coverage run rewrites assemblies on disk, so it must be alone; test runs
	/// share the lock.
	/// </summary>
	/// <returns>The lock, or <see langword="null"/> when a run that excludes this one holds it, or it cannot be made.</returns>
	public IDisposable? Lock(bool exclusive)
	{
		string path = Path.Join(_folder, "outputs.lock");
		try
		{
			Prepare(_folder);
			if (!File.Exists(path))
			{
				using FileStream created = new(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
			}

			return exclusive
				? new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
				: new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	private string MapPath(string project, string configuration)
	{
		string name = Path.GetRelativePath(root, project).Replace('\\', '/');
		string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name + "\n" + configuration)))[..16];
		return Path.Join(_folder, "coverage", $"{Path.GetFileNameWithoutExtension(project)}-{key}.json");
	}

	// The folder ignores itself, so that a map is never a change of a workspace that does not ignore obj.
	private void Prepare(string folder)
	{
		Directory.CreateDirectory(folder);
		string ignore = Path.Join(_folder, ".gitignore");
		if (!File.Exists(ignore))
		{
			File.WriteAllText(ignore, "*\n");
		}
	}
}
