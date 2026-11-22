// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// A temporary directory with a source directory (<c>src</c>) and the place of an output directory (<c>out</c>, not created until
/// a test or the converter creates it). Every test owns one and deletes it when done.
/// </summary>
internal sealed class BundleWorkspace : IDisposable
{
	private bool _disposed;

	/// <summary>Creates a workspace with an empty source directory.</summary>
	internal BundleWorkspace()
	{
		Root = Path.Combine(Path.GetTempPath(), "textextract-cli-tests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Source);
	}

	/// <summary>Gets the temporary directory that holds the source directory and the output directory.</summary>
	internal string Root { get; }

	/// <summary>Gets the path of the source directory.</summary>
	internal string Source => Path.Combine(Root, "src");

	/// <summary>Gets the path of the output directory.</summary>
	internal string Output => Path.Combine(Root, "out");

	/// <summary>Writes a text file (UTF-8 without byte-order mark) into the source directory.</summary>
	/// <param name="relativePath">The path relative to the source directory, with <c>/</c> separators.</param>
	/// <param name="text">The text, written as given.</param>
	internal void AddSource(string relativePath, string text)
	{
		WriteBytes(Source, relativePath, Texts.Utf8().GetBytes(text));
	}

	/// <summary>Writes a file with the given bytes into the source directory.</summary>
	/// <param name="relativePath">The path relative to the source directory, with <c>/</c> separators.</param>
	/// <param name="bytes">The bytes.</param>
	internal void AddSourceBytes(string relativePath, byte[] bytes)
	{
		WriteBytes(Source, relativePath, bytes);
	}

	/// <summary>Creates a sub-directory of the source directory.</summary>
	/// <param name="relativePath">The path relative to the source directory, with <c>/</c> separators.</param>
	internal void AddSourceDirectory(string relativePath)
	{
		Directory.CreateDirectory(Combine(Source, relativePath));
	}

	/// <summary>Deletes a file of the source directory.</summary>
	/// <param name="relativePath">The path relative to the source directory, with <c>/</c> separators.</param>
	internal void RemoveSource(string relativePath)
	{
		File.Delete(Combine(Source, relativePath));
	}

	/// <summary>Writes a text file (UTF-8 without byte-order mark) into the output directory, creating the directory when needed.</summary>
	/// <param name="relativePath">The path relative to the output directory, with <c>/</c> separators.</param>
	/// <param name="text">The text, written as given.</param>
	internal void AddOutput(string relativePath, string text)
	{
		WriteBytes(Output, relativePath, Texts.Utf8().GetBytes(text));
	}

	/// <summary>Creates a sub-directory of the output directory (and the output directory).</summary>
	/// <param name="relativePath">The path relative to the output directory, with <c>/</c> separators.</param>
	internal void AddOutputDirectory(string relativePath)
	{
		Directory.CreateDirectory(Combine(Output, relativePath));
	}

	/// <summary>
	/// Writes the smallest valid source directory: <c>LICENSE</c>, <c>NTC_TEMPLATES_VERSION</c>, the template <c>a</c> and an index
	/// with one entry for it. Converted with the default arguments it gives no diagnostic.
	/// </summary>
	/// <param name="versionText">The content of the version file.</param>
	internal void AddMinimalCollection(string versionText = SampleTexts.DEFAULT_TAG + "\n")
	{
		AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		AddSource("NTC_TEMPLATES_VERSION", versionText);
		AddSource("a.textfsm", SampleTexts.GoodLegacy());
		AddSource("index", SampleTexts.LegacyIndex("a"));
	}

	/// <summary>
	/// Fills the output directory with the files of an earlier bundle and with files of other names, so that a test can tell what
	/// was replaced, deleted or left alone.
	/// </summary>
	internal void AddPreviousBundle()
	{
		AddOutput("a.textextract", "stale a, much longer than anything the converter writes for this template, so that a partial overwrite shows\n");
		AddOutput("gone.textextract", "a template that disappeared\n");
		AddOutput("index.textextract-catalog", "stale catalog\n");
		AddOutput("LICENSE", "stale licence, longer than the one in the source directory\n");
		AddOutput("NTC_TEMPLATES_VERSION", "v0.0.1\n");
		AddOutput("notes.txt", "my notes\n");
		AddOutput("README.md", "readme\n");
	}

	/// <summary>Runs <c>convert</c> on the source and output directories of the workspace.</summary>
	/// <param name="additionalArguments">The arguments after the two directories.</param>
	/// <returns>The result of the process.</returns>
	internal ProbeResult Run(params ReadOnlySpan<string> additionalArguments)
	{
		return ConverterProbe.Run(["convert", Source, Output, .. additionalArguments]);
	}

	/// <summary>Runs the converter with the given arguments.</summary>
	/// <param name="arguments">All arguments.</param>
	/// <param name="workingDirectory">The working directory of the process, or <see langword="null"/> for the root of the workspace.</param>
	/// <param name="timeout">How long to wait for the process, or <see langword="null"/> for the default.</param>
	/// <returns>The result of the process.</returns>
	internal ProbeResult RunWith(IReadOnlyList<string> arguments, string? workingDirectory = null, TimeSpan? timeout = null)
	{
		return ConverterProbe.Run(arguments, workingDirectory ?? Root, timeout);
	}

	/// <summary>Takes a snapshot of the source directory.</summary>
	/// <returns>The snapshot.</returns>
	internal TreeSnapshot SnapshotSource()
	{
		return TreeSnapshot.Take(Source);
	}

	/// <summary>Takes a snapshot of the output directory.</summary>
	/// <returns>The snapshot.</returns>
	internal TreeSnapshot SnapshotOutput()
	{
		return TreeSnapshot.Take(Output);
	}

	/// <summary>Deletes the source and output directories (whatever they are) and creates an empty source directory.</summary>
	internal void Reset()
	{
		Delete(Source);
		Delete(Output);
		Directory.CreateDirectory(Source);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		if (Directory.Exists(Root))
		{
			Directory.Delete(Root, recursive: true);
		}
	}

	private static string Combine(string baseDirectory, string relativePath)
	{
		return Path.Combine(baseDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
	}

	private static void WriteBytes(string baseDirectory, string relativePath, byte[] bytes)
	{
		string path = Combine(baseDirectory, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllBytes(path, bytes);
	}

	private static void Delete(string path)
	{
		if (Directory.Exists(path))
		{
			Directory.Delete(path, recursive: true);
		}
		else if (File.Exists(path))
		{
			File.Delete(path);
		}
	}
}
