#nullable enable

using System;
using System.IO;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Creates the files that hold secrets or the data of containers.
/// </summary>
internal static class PrivateFile
{
	/// <summary>
	/// Creates a file that only its owner can read and write.
	/// </summary>
	/// <param name="path">The path of the file, which must not exist.</param>
	/// <param name="access">The access to open the file with.</param>
	/// <param name="options">The options to open the file with.</param>
	/// <returns>The stream of the new file.</returns>
	/// <exception cref="IOException">Thrown when the file exists or cannot be created.</exception>
	public static FileStream Create(string path, FileAccess access = FileAccess.Write, FileOptions options = FileOptions.None)
	{
		FileStreamOptions streamOptions = new() { Mode = FileMode.CreateNew, Access = access, Options = options };

		// The temporary folder of Windows belongs to the user already.
		if (!OperatingSystem.IsWindows())
		{
			streamOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		}

		return new FileStream(path, streamOptions);
	}
}
