// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Samples;

/// <summary>
/// A folder of the temporary files of one run, removed when the sample ends.
/// </summary>
internal sealed class TempFolder : IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ssh-sample-");

	/// <summary>Gets a path inside the folder.</summary>
	/// <param name="name">The name of the file or folder.</param>
	/// <returns>The full path.</returns>
	public string File(string name) => Path.Combine(_folder.FullName, name);

	/// <summary>Creates a folder inside the folder.</summary>
	/// <param name="name">The name of the new folder.</param>
	/// <returns>The full path.</returns>
	public string Folder(string name) => _folder.CreateSubdirectory(name).FullName;

	/// <summary>Removes the folder and what is in it.</summary>
	public void Dispose() => _folder.Delete(recursive: true);
}
