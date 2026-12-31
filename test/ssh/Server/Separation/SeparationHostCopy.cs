// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>A copy of the separation test host in a folder of its own, by which a Windows test knows its processes.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SeparationHostCopy : IDisposable
{
	/// <summary>The argument of the test host that names a file while which it says nothing.</summary>
	public const string SILENT_WHILE = "--silent-while=";

	private const string HOST = "GoldBull.Ssh.SeparationHost";

	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("goldbull-ssh-host-");

	public SeparationHostCopy()
	{
		foreach (string file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*", SearchOption.AllDirectories))
		{
			string copy = Path.Combine(_folder.FullName, Path.GetRelativePath(AppContext.BaseDirectory, file));
			_ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
			File.Copy(file, copy);
		}
	}

	/// <summary>Gets the path of the executable of the copy.</summary>
	/// <value>The full path.</value>
	public string Program => Path.Combine(_folder.FullName, HOST + ".exe");

	/// <summary>Puts the executable back after a test removed it.</summary>
	public void Restore()
	{
		if (!File.Exists(Program))
		{
			File.Copy(Path.Combine(AppContext.BaseDirectory, HOST + ".exe"), Program);
		}
	}

	/// <summary>Gets the running processes of the copy.</summary>
	/// <returns>Their identifiers.</returns>
	public int[] Processes()
	{
		List<int> found = [];

		foreach (Process process in Process.GetProcessesByName(HOST))
		{
			using (process)
			{
				try
				{
					// The name of the folder alone, as the system may give the path in another form than asked for.
					if (process.MainModule?.FileName.Contains(_folder.Name, StringComparison.OrdinalIgnoreCase) == true)
					{
						found.Add(process.Id);
					}
				}
				catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
				{
					// It ended meanwhile, or is another user's.
				}
			}
		}

		return [.. found];
	}

	public void Dispose()
	{
		try
		{
			_folder.Delete(recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A process that is just ending still holds its program; the folder stays in the temporary folder.
		}
	}
}
