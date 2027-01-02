// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// One file of a change, with its text before and after and every document that holds it.
/// </summary>
internal sealed record FileChange(string Path, SourceText Before, SourceText After, IReadOnlyList<DocumentId> Documents);

/// <summary>
/// The text changes between two solutions, taken file by file so that linked and multi-targeted documents agree.
/// </summary>
internal sealed class SolutionChange
{
	private const int PREVIEW_ID_LENGTH = 16;

	private SolutionChange(Solution changed, IReadOnlyList<FileChange> files)
	{
		Changed = changed;
		Files = files;
	}

	/// <summary>Gets the solution with every document of a changed file holding the new text.</summary>
	public Solution Changed { get; }

	/// <summary>Gets the changed files, ordered by path.</summary>
	public IReadOnlyList<FileChange> Files { get; }

	/// <summary>
	/// Collects the changes of <paramref name="changed"/> against the loaded solution, or says why they cannot be made.
	/// </summary>
	public static async Task<(SolutionChange? Change, string? Refusal)> CreateAsync(
		LoadedWorkspace workspace,
		string root,
		Solution changed,
		CancellationToken cancellationToken)
	{
		Solution original = workspace.Solution;
		Dictionary<string, (SourceText Before, HashSet<TextChange> Changes)> files = new(SolutionLoader.PathComparer);
		foreach (DocumentId id in changed.GetChanges(original).GetProjectChanges().SelectMany(static project => project.GetChangedDocuments()))
		{
			Document before = original.GetDocument(id)!;
			Document after = changed.GetDocument(id)!;
			SourceText oldText = await before.GetTextAsync(cancellationToken).ConfigureAwait(false);
			IEnumerable<TextChange> changes = await after.GetTextChangesAsync(before, cancellationToken).ConfigureAwait(false);
			if (!changes.Any())
			{
				continue;
			}

			if (before.FilePath is not { } path || !workspace.Contains(path))
			{
				return (null, $"It would change '{before.FilePath ?? before.Name}', which is outside the workspace.");
			}

			if (IsGenerated(root, path))
			{
				return (null, $"It would change the generated file '{Path.GetRelativePath(root, path)}', which the next build writes again.");
			}

			if (!files.TryGetValue(path, out (SourceText Before, HashSet<TextChange> Changes) file))
			{
				file = (oldText, []);
				files.Add(path, file);
			}

			file.Changes.UnionWith(changes);
		}

		Solution merged = original;
		List<FileChange> result = [];
		foreach ((string path, (SourceText before, HashSet<TextChange> changes)) in files.OrderBy(static file => file.Key, SolutionLoader.PathComparer))
		{
			TextChange[] ordered = [.. changes.OrderBy(static change => change.Span.Start).ThenBy(static change => change.Span.End)];
			for (int index = 1; index < ordered.Length; index++)
			{
				if (ordered[index].Span.Start < ordered[index - 1].Span.End || ordered[index].Span.Start == ordered[index - 1].Span.Start)
				{
					return (null, $"The projects that share '{path}' would change it differently.");
				}
			}

			SourceText after = before.WithChanges(ordered);
			IReadOnlyList<DocumentId> documents = original.GetDocumentIdsWithFilePath(path);
			foreach (DocumentId id in documents.Where(id => original.GetDocument(id) is not null))
			{
				merged = merged.WithDocumentText(id, after);
			}

			result.Add(new FileChange(path, before, after, documents));
		}

		return (new SolutionChange(merged, result), null);
	}

	/// <summary>
	/// Gets the errors the change adds to the changed projects and the projects that depend on them.
	/// </summary>
	public async Task<IReadOnlyList<string>> FindNewErrorsAsync(Solution original, CancellationToken cancellationToken)
	{
		List<string> added = [];
		foreach (ProjectId id in AffectedProjects(original, Files.SelectMany(static file => file.Documents).Select(static document => document.ProjectId)))
		{
			Dictionary<(string Id, string File), int> known = [];
			foreach (Diagnostic diagnostic in await ErrorsAsync(original.GetProject(id)!, cancellationToken).ConfigureAwait(false))
			{
				(string, string) key = (diagnostic.Id, diagnostic.Location.GetLineSpan().Path ?? string.Empty);
				known[key] = known.GetValueOrDefault(key) + 1;
			}

			foreach (Diagnostic diagnostic in await ErrorsAsync(Changed.GetProject(id)!, cancellationToken).ConfigureAwait(false))
			{
				FileLinePositionSpan span = diagnostic.Location.GetLineSpan();
				(string, string) key = (diagnostic.Id, span.Path ?? string.Empty);
				if (known.GetValueOrDefault(key) > 0)
				{
					known[key]--;
					continue;
				}

				added.Add(string.Create(
					CultureInfo.InvariantCulture,
					$"{span.Path}:{span.StartLinePosition.Line + 1}: {diagnostic.Id} {diagnostic.GetMessage(CultureInfo.InvariantCulture)}"));
			}
		}

		return [.. added.Distinct()];
	}

	/// <summary>
	/// Gets the given projects and every project that depends on one of them.
	/// </summary>
	public static IReadOnlyList<ProjectId> AffectedProjects(Solution solution, IEnumerable<ProjectId> projects)
	{
		ProjectDependencyGraph graph = solution.GetProjectDependencyGraph();
		HashSet<ProjectId> affected = [.. projects];
		foreach (ProjectId id in affected.ToArray())
		{
			affected.UnionWith(graph.GetProjectsThatTransitivelyDependOnThisProject(id));
		}

		return [.. affected];
	}

	/// <summary>
	/// Gets the id of this change: the same files with the same texts before and after give the same id.
	/// </summary>
	public string GetPreviewId(string root)
	{
		StringBuilder content = new();
		foreach (FileChange file in Files)
		{
			foreach (string part in (string[])[Path.GetRelativePath(root, file.Path), file.Before.ToString(), file.After.ToString()])
			{
				// The length keeps the parts apart.
				_ = content.Append(part.Length).Append(':').Append(part);
			}
		}

		return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content.ToString())))[..PREVIEW_ID_LENGTH];
	}

	/// <summary>
	/// Gets the changed lines of a file.
	/// </summary>
	public static IReadOnlyList<LineEdit> Describe(FileChange file)
	{
		TextLineCollection lines = file.Before.Lines;
		List<(int First, int Last, List<TextChange> Changes)> blocks = [];
		foreach (TextChange change in file.After.GetTextChanges(file.Before).OrderBy(static change => change.Span.Start))
		{
			int first = lines.GetLineFromPosition(change.Span.Start).LineNumber;
			int last = lines.GetLineFromPosition(change.Span.End).LineNumber;
			if (blocks.Count > 0 && first <= blocks[^1].Last)
			{
				blocks[^1].Changes.Add(change);
				blocks[^1] = (blocks[^1].First, Math.Max(last, blocks[^1].Last), blocks[^1].Changes);
			}
			else
			{
				blocks.Add((first, last, [change]));
			}
		}

		return
		[
			.. blocks.Select(block =>
			{
				int start = lines[block.First].Start;
				SourceText before = SourceText.From(file.Before.ToString(TextSpan.FromBounds(start, lines[block.Last].End)));
				SourceText after = before.WithChanges(block.Changes.Select(change =>
					new TextChange(new TextSpan(change.Span.Start - start, change.Span.Length), change.NewText ?? string.Empty)));
				return new LineEdit(block.First + 1, before.ToString(), after.ToString());
			}),
		];
	}

	/// <summary>
	/// Writes the new texts, in the encoding of each file, and only when every file is still as it was loaded.
	/// </summary>
	/// <returns>Why nothing was written, or <see langword="null"/>.</returns>
	public async Task<string?> WriteAsync(CancellationToken cancellationToken)
	{
		List<(string Path, byte[] Content)> writes = [];
		foreach (FileChange file in Files)
		{
			byte[] bytes = await File.ReadAllBytesAsync(file.Path, cancellationToken).ConfigureAwait(false);
			Encoding encoding = DetectEncoding(bytes);
			int preamble = bytes.AsSpan().StartsWith(encoding.Preamble) ? encoding.Preamble.Length : 0;
			string text;
			try
			{
				text = encoding.GetString(bytes, preamble, bytes.Length - preamble);
			}
			catch (DecoderFallbackException)
			{
				return $"'{file.Path}' is not in an encoding that can be written back unchanged.";
			}

			if (text != file.Before.ToString())
			{
				return $"'{file.Path}' changed since it was loaded.";
			}

			writes.Add((file.Path, [.. bytes.AsSpan(0, preamble), .. encoding.GetBytes(file.After.ToString())]));
		}

		// Not cancellable, so that a cancellation does not leave a part of the change.
		foreach ((string path, byte[] content) in writes)
		{
			await File.WriteAllBytesAsync(path, content, CancellationToken.None).ConfigureAwait(false);
		}

		return null;
	}

	private static Encoding DetectEncoding(byte[] bytes)
	{
		if (bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble))
		{
			return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
		}

		if (bytes.AsSpan().StartsWith(Encoding.Unicode.Preamble))
		{
			return new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);
		}

		return bytes.AsSpan().StartsWith(Encoding.BigEndianUnicode.Preamble)
			? new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true)
			: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
	}

	private static async Task<IEnumerable<Diagnostic>> ErrorsAsync(Project project, CancellationToken cancellationToken)
	{
		Compilation? compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
		return compilation?.GetDiagnostics(cancellationToken)
			.Where(static diagnostic => diagnostic.DefaultSeverity == DiagnosticSeverity.Error) ?? [];
	}

	private static bool IsGenerated(string root, string path) =>
		Path.GetRelativePath(root, path)
			.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
			.Contains("obj", StringComparer.OrdinalIgnoreCase);
}
