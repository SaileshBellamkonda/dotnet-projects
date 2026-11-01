// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// A uniquely named temporary directory that is deleted on disposal, where the scripts of the file transfer run against real files.
/// </summary>
internal sealed class ScriptTempDirectory : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="ScriptTempDirectory"/> class and creates the directory.</summary>
	public ScriptTempDirectory()
	{
		// The links are resolved so that a linked temp root (macOS /var) does not skew the comparisons with what the shell prints.
		Path = RealPath(Directory.CreateTempSubdirectory("nettiller-tests-").FullName);
	}

	/// <summary>Gets the full path of the directory.</summary>
	public string Path { get; }

	/// <summary>Resolves the symbolic links of every segment of a directory path.</summary>
	/// <param name="path">The path of an existing directory.</param>
	/// <returns>The path without symbolic links and without a trailing separator.</returns>
	public static string RealPath(string path)
	{
		string full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
		string? parent = System.IO.Path.GetDirectoryName(full);
		if (parent is null)
		{
			return full;
		}

		string candidate = System.IO.Path.Combine(RealPath(parent), System.IO.Path.GetFileName(full));
		FileSystemInfo? target = Directory.ResolveLinkTarget(candidate, returnFinalTarget: true);

		// A target can itself lie below a link, so it is resolved in turn.
		return target is null ? candidate : RealPath(target.FullName);
	}

	/// <summary>Combines the directory with relative segments.</summary>
	/// <param name="segments">The relative segments.</param>
	/// <returns>The full path.</returns>
	public string Combine(params ReadOnlySpan<string> segments) => System.IO.Path.Combine([Path, .. segments]);

	/// <summary>Writes a file (creating its directory).</summary>
	/// <param name="relativePath">The path relative to the directory.</param>
	/// <param name="content">The content.</param>
	/// <returns>The full path.</returns>
	public string WriteFile(string relativePath, byte[] content)
	{
		string full = Combine(relativePath);
		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
		File.WriteAllBytes(full, content);
		return full;
	}

	/// <summary>Creates a symbolic link, or skips the running test where links cannot be created.</summary>
	/// <param name="linkPath">The full path of the link.</param>
	/// <param name="target">The link target.</param>
	/// <param name="directory">Whether the target is a directory.</param>
	public static void CreateLinkOrSkip(string linkPath, string target, bool directory)
	{
		try
		{
			if (directory)
			{
				Directory.CreateSymbolicLink(linkPath, target);
			}
			else
			{
				File.CreateSymbolicLink(linkPath, target);
			}
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
		{
			Assert.Skip($"Symbolic links cannot be created here: {ex.GetType().Name}.");
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		try
		{
			Directory.Delete(Path, recursive: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			_ = ex;
		}
	}
}
