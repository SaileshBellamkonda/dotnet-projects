// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// A uniquely named temporary directory that is deleted on disposal.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="TempDirectory"/> class and creates the directory.</summary>
	public TempDirectory()
	{
		// Resolve the temp path through the file system first so that a symlinked temp root (macOS /var) does not skew comparisons.
		string baseDirectory = Directory.ResolveLinkTarget(System.IO.Path.GetTempPath().TrimEnd(System.IO.Path.DirectorySeparatorChar), true)?.FullName ?? System.IO.Path.GetTempPath();
		Path = System.IO.Path.Combine(baseDirectory, "nettiller-tests-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path);
	}

	/// <summary>Gets the full path of the directory.</summary>
	public string Path { get; }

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
