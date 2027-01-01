// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Sample.Expressions;

/// <summary>
/// Loads an import from one folder. A document chooses the reference, so the resolver decides what it may reach: only a
/// plain file that lies directly in the folder. Without a resolver, every import is an error.
/// </summary>
/// <param name="folder">The only folder that imports are read from.</param>
internal sealed class FolderImportResolver(string folder) : ILodeImportResolver
{
	private readonly string _folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

	/// <inheritdoc/>
	public async ValueTask<LodeImportResult> ResolveAsync(string reference, string? importingSource, int maxBytes, CancellationToken cancellationToken = default)
	{
		string path = Path.GetFullPath(reference, _folder);
		if (!string.Equals(Path.GetDirectoryName(path), _folder, StringComparison.Ordinal))
		{
			return LodeImportResult.Blocked;
		}

		FileInfo file = new(path);
		if (!file.Exists)
		{
			return LodeImportResult.NotFound;
		}

		// A link could point outside the folder.
		if (file.LinkTarget is not null)
		{
			return LodeImportResult.Blocked;
		}

		// One byte more than accepted is enough for the evaluator to refuse a file that is too large.
		FileStream stream = file.OpenRead();
		await using (stream.ConfigureAwait(false))
		{
			byte[] content = new byte[(int)Math.Min(stream.Length, maxBytes + 1L)];
			await stream.ReadExactlyAsync(content, cancellationToken).ConfigureAwait(false);
			return LodeImportResult.Loaded(content, path);
		}
	}
}
