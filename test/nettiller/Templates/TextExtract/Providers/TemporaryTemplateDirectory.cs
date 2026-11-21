// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>A directory in the temporary folder of the machine that is deleted, with everything below it, when it is disposed; it holds the template directories of the tests.</summary>
internal sealed class TemporaryTemplateDirectory : IDisposable
{
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="TemporaryTemplateDirectory"/> class and creates the directory.</summary>
	internal TemporaryTemplateDirectory()
	{
		FullPath = Directory.CreateTempSubdirectory("nettiller-templates-").FullName;
	}

	/// <summary>Gets the full path of the directory.</summary>
	internal string FullPath { get; }

	/// <summary>Writes a text file as UTF-8 without a byte-order mark and with line feeds, whatever the line ends of the text are.</summary>
	/// <param name="relativePath">The path of the file below the directory, with <c>/</c> as the separator; the folders on the way are created.</param>
	/// <param name="text">The text.</param>
	/// <returns>The full path of the file.</returns>
	internal string WriteText(string relativePath, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
		ArgumentNullException.ThrowIfNull(text);

		string path = Path.Combine(FullPath, relativePath.Replace('/', Path.DirectorySeparatorChar));
		_ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text.ReplaceLineEndings("\n"), new UTF8Encoding(false));
		return path;
	}

	/// <summary>Writes the catalog and one file per template, the way a consumer lays a template directory out.</summary>
	/// <param name="catalog">The text of <c>index.textextract-catalog</c>.</param>
	/// <param name="templates">The template texts by name; each is written as <c>&lt;name&gt;.textextract</c>.</param>
	/// <param name="subdirectory">A folder below the directory that receives the files, or <see langword="null"/> for the directory itself.</param>
	/// <returns>The full path of the folder that holds the collection.</returns>
	internal string WriteCollection(string catalog, IReadOnlyDictionary<string, string> templates, string? subdirectory = null)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		ArgumentNullException.ThrowIfNull(templates);

		string prefix = subdirectory is null ? string.Empty : subdirectory + "/";
		_ = WriteText(prefix + "index.textextract-catalog", catalog);
		foreach (KeyValuePair<string, string> template in templates)
		{
			_ = WriteText(prefix + template.Key + ".textextract", template.Value);
		}

		return subdirectory is null ? FullPath : Path.Combine(FullPath, subdirectory);
	}

	/// <summary>Deletes the directory.</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		if (Directory.Exists(FullPath))
		{
			Directory.Delete(FullPath, recursive: true);
		}
	}
}
