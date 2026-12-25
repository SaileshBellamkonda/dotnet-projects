// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A uniquely named temporary directory that is deleted on disposal.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
	public TempDirectory()
	{
		// The temp path is resolved through the file system first, so that a linked temp root (macOS /var) does not look like a link out of the root.
		string baseDirectory = Directory.ResolveLinkTarget(System.IO.Path.GetTempPath().TrimEnd(System.IO.Path.DirectorySeparatorChar), true)?.FullName ?? System.IO.Path.GetTempPath();
		Path = System.IO.Path.Combine(baseDirectory, "lifecycle-tests-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path);
	}

	public string Path { get; }

	public string Combine(params ReadOnlySpan<string> segments) => System.IO.Path.Combine([Path, .. segments]);

	/// <summary>Writes a UTF-8 file without a byte order mark and returns its full path.</summary>
	public string Write(string relativePath, string content) => WriteBytes(relativePath, Encoding.UTF8.GetBytes(content));

	public string WriteBytes(string relativePath, byte[] content)
	{
		string full = Combine(relativePath);
		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
		File.WriteAllBytes(full, content);
		return full;
	}

	/// <summary>Creates a symbolic link, or skips the running test where links cannot be created.</summary>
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

	public void Dispose()
	{
		try
		{
			Directory.Delete(Path, recursive: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// A temp directory that stays behind does not fail a test.
		}
	}
}
