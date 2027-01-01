// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema.Testing;

/// <summary>
/// A folder of a test, with a folder <c>root</c> that is the one to allow.
/// </summary>
internal sealed class TempFolder : IDisposable
{
	/// <summary>Initializes the folders.</summary>
	public TempFolder()
	{
		Outer = Directory.CreateTempSubdirectory("lode-schema-").FullName;
		Root = Directory.CreateDirectory(Path.Combine(Outer, "root")).FullName;
	}

	/// <summary>Gets the folder around the allowed one.</summary>
	/// <value>A full path.</value>
	public string Outer { get; }

	/// <summary>Gets the folder to allow.</summary>
	/// <value>A full path.</value>
	public string Root { get; }

	/// <summary>Gets the path of a document in the allowed folder.</summary>
	/// <value>The file need not exist.</value>
	public string Document => Path.Combine(Root, "data.lode");

	/// <summary>Writes a file.</summary>
	/// <param name="path">The path, relative to the allowed folder.</param>
	/// <param name="content">The text.</param>
	/// <returns>The full path.</returns>
	public string Write(string path, string content)
	{
		string full = Path.GetFullPath(Path.Combine(Root, path));
		Directory.CreateDirectory(Path.GetDirectoryName(full) ?? Root);
		File.WriteAllText(full, content);
		return full;
	}

	/// <inheritdoc/>
	public void Dispose()
		=> Directory.Delete(Outer, recursive: true);
}
