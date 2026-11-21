// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// A directory in the temporary folder of the machine that is deleted, with everything below it, when it is disposed; it holds the small fixture trees of the unit tests.
/// </summary>
internal sealed class TemporaryDirectory : IDisposable
{
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="TemporaryDirectory"/> class and creates the directory.</summary>
	internal TemporaryDirectory()
	{
		FullPath = Directory.CreateTempSubdirectory("nettiller-textextract-conformance-").FullName;
	}

	/// <summary>Gets the full path of the directory.</summary>
	internal string FullPath { get; }

	/// <summary>Writes a text file as UTF-8 without a byte-order mark, creating the folders on the way.</summary>
	/// <param name="relativePath">The path below the directory, with <c>/</c> as the separator.</param>
	/// <param name="text">The text, written as it is.</param>
	/// <returns>The full path of the file.</returns>
	internal string WriteText(string relativePath, string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return WriteBytes(relativePath, new UTF8Encoding(false).GetBytes(text));
	}

	/// <summary>Writes a file, creating the folders on the way.</summary>
	/// <param name="relativePath">The path below the directory, with <c>/</c> as the separator.</param>
	/// <param name="bytes">The content.</param>
	/// <returns>The full path of the file.</returns>
	internal string WriteBytes(string relativePath, byte[] bytes)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
		ArgumentNullException.ThrowIfNull(bytes);

		string path = Path.Combine(FullPath, relativePath.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllBytes(path, bytes);
		return path;
	}

	/// <summary>Deletes the directory.</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		Directory.Delete(FullPath, recursive: true);
	}
}
