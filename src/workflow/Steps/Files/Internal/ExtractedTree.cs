// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>What one extraction makes below its temporary folder. Every entry passes here, where its name and the limits are judged.</summary>
/// <remarks>Entry names are content of the archive, so no message holds one.</remarks>
/// <param name="folder">The canonical path of the empty folder that takes the content.</param>
/// <param name="maxEntries">The most entries of the archive, and the most files and folders that they make.</param>
/// <param name="maxBytes">The most bytes of all files together.</param>
/// <param name="maxFileBytes">The most bytes of one file.</param>
/// <param name="archiveMode">The Unix permissions of the archive, which no file exceeds, or <see langword="null"/> on Windows.</param>
internal sealed class ExtractedTree(string folder, int maxEntries, long maxBytes, long maxFileBytes, UnixFileMode? archiveMode)
{
	// Each level of a tree is a level of recursion for whoever removes it
	private const int MAX_DEPTH = 128;

	private const int BUFFER_SIZE = 81_920;

	// Relative path and whether it is a folder
	private readonly Dictionary<string, bool> _made = new(StringComparer.Ordinal);
	private readonly List<string> _folders = [];
	private readonly List<string> _files = [];
	private int _entryCount;

	/// <summary>Gets the folders, relative and each after the one that holds it.</summary>
	public IReadOnlyList<string> Folders => _folders;

	/// <summary>Gets the files, relative.</summary>
	public IReadOnlyList<string> Files => _files;

	/// <summary>Gets the bytes written.</summary>
	public long ByteCount { get; private set; }

	public void AddFolder(string name)
	{
		CountEntry();
		MakeFolders(Parts(name));
	}

	/// <summary>Writes the content of one file entry.</summary>
	/// <param name="name">The name of the entry.</param>
	/// <param name="content">The expanded content of the entry.</param>
	/// <param name="length">The length that the archive states, which the content has to have.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the file is written.</returns>
	public async Task AddFileAsync(string name, Stream content, long length, CancellationToken cancellationToken)
	{
		CountEntry();
		string[] parts = Parts(name);
		if (parts.Length == 0 || name.EndsWith('/'))
		{
			throw NameRefused();
		}

		string relative = Path.Join(MakeFolders(parts.AsSpan(..^1)), parts[^1]);
		if (_made.ContainsKey(relative))
		{
			throw SamePlace();
		}

		Claim(relative, isFolder: false);
		long limit = Math.Min(maxFileBytes, maxBytes - ByteCount);
		FileStream file = new(Full(relative), FileMode.CreateNew, FileAccess.Write, FileShare.None, BUFFER_SIZE, useAsync: true);
		await using (file.ConfigureAwait(false))
		{
			FileContent.Restrict(file, replaced: null, archiveMode);

			// The bytes that come out are counted, whatever the archive states
			CappedStream capped = new(content, limit, leaveOpen: true);
			await using (capped.ConfigureAwait(false))
			{
				try
				{
					await capped.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
				}
				catch (IOException) when (capped.LimitExceeded)
				{
					throw limit == maxFileBytes
						? Refusal.Because($"A file of the archive is larger than {maxFileBytes} bytes.")
						: Refusal.Because($"The archive expands to more than {maxBytes} bytes.");
				}
			}

			if (file.Position != length)
			{
				throw Refusal.Because("The archive is cut off or states a wrong size for an entry.");
			}

			ByteCount += length;
		}

		_files.Add(relative);
	}

	// Names are refused the same way on every platform, so an archive is not safe on one worker and harmful on another
	private static string[] Parts(string name)
	{
		if (name.Length == 0 || name[0] == '/' || name.AsSpan().ContainsAny('\\', ':') || name.Any(char.IsControl))
		{
			throw NameRefused();
		}

		List<string> parts = [];
		foreach (string part in name.Split('/'))
		{
			if (part is "" or ".")
			{
				continue;
			}

			// ".." and its likes; Windows also drops a dot or space at the end, which then names another file
			if (part.AsSpan().Trim(". ").IsEmpty || (OperatingSystem.IsWindows() && part[^1] is '.' or ' '))
			{
				throw NameRefused();
			}

			parts.Add(part);
		}

		return parts.Count <= MAX_DEPTH ? [.. parts] : throw Refusal.Because($"An entry of the archive is nested more than {MAX_DEPTH} folders deep.");
	}

	private static StepFailureException NameRefused()
		=> Refusal.Because("An entry name of the archive is not allowed: rooted, '..', a backslash, a drive, a colon or a control character.");

	private static StepFailureException SamePlace() => Refusal.Because("Two entries of the archive are for the same place.");

	private string MakeFolders(ReadOnlySpan<string> parts)
	{
		string relative = string.Empty;
		foreach (string part in parts)
		{
			relative = Path.Join(relative, part);
			if (_made.TryGetValue(relative, out bool isFolder))
			{
				if (!isFolder)
				{
					throw SamePlace();
				}

				continue;
			}

			Claim(relative, isFolder: true);
			Directory.CreateDirectory(Full(relative));
			_folders.Add(relative);
		}

		return relative;
	}

	private void CountEntry()
	{
		if (++_entryCount > maxEntries)
		{
			throw Refusal.Because($"The archive holds more than {maxEntries} entries.");
		}
	}

	// Folders that only a name implies take room on disk too
	private void Claim(string relative, bool isFolder)
	{
		if (_made.Count == maxEntries)
		{
			throw Refusal.Because($"The archive holds more than {maxEntries} entries.");
		}

		_made.Add(relative, isFolder);
	}

	// Windows reads some names, those of devices, as another path altogether
	private string Full(string relative)
	{
		string path = Path.Join(folder, relative);
		return string.Equals(Path.GetFullPath(path), path, StringComparison.Ordinal) ? path : throw NameRefused();
	}
}
