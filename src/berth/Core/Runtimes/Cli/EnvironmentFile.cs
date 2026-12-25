#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// A temporary env file that only its owner can read. It keeps values, which may be secrets, out of the arguments.
/// </summary>
internal sealed class EnvironmentFile : IDisposable
{
	private EnvironmentFile(string path) => Path = path;

	/// <summary>
	/// Gets the path of the file on the host.
	/// </summary>
	/// <value>The path, which a runtime translates with <see cref="IContainerRuntime.ToRuntimePath" /> before use.</value>
	public string Path { get; }

	/// <summary>
	/// Writes the lines into a new file.
	/// </summary>
	/// <param name="lines">The lines, see <see cref="ContainerEnvironment.FileLines" />.</param>
	/// <returns>The file, which disposing removes.</returns>
	public static EnvironmentFile Create(IEnumerable<string> lines)
	{
		string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "berth-" + System.IO.Path.GetRandomFileName() + ".env");

		FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };

		// The temporary folder of Windows belongs to the user already.
		if (!OperatingSystem.IsWindows())
		{
			options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		}

		EnvironmentFile file = new(path);

		try
		{
			using StreamWriter writer = new(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), options);

			foreach (string line in lines)
			{
				writer.Write(line);
				writer.Write('\n');
			}
		}
		catch
		{
			file.Dispose();
			throw;
		}

		return file;
	}

	/// <summary>
	/// Removes the file.
	/// </summary>
	public void Dispose() => File.Delete(Path);
}
