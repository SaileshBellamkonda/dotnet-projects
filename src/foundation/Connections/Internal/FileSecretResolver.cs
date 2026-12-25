// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Connections.Internal;

/// <summary>Resolves <c>secret:file:{path}</c> to the content of a file below <c>ConnectionSecrets:FileRoot</c>.</summary>
/// <param name="configuration">The configuration that names the root.</param>
/// <remarks>
/// <para>
/// Links are followed, as mounted secrets use them, and the file they lead to has to be below the root too. Without a root nothing resolves. The root is
/// the operator's: a party that can write into it can change a link between the check and the read.
/// </para>
/// </remarks>
internal sealed class FileSecretResolver(IConfiguration configuration) : ISecretResolver
{
	private const int MAX_BYTES = 64 * 1024;

	// What the operating systems allow, so that links that point at each other end
	private const int MAX_LINKS = 40;

	/// <inheritdoc />
	public string Scheme => "file";

	/// <inheritdoc />
	public async ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken)
	{
		string? root = configuration["ConnectionSecrets:FileRoot"];
		if (string.IsNullOrWhiteSpace(root) || Path.IsPathRooted(reference))
		{
			return null;
		}

		string fullRoot = Path.GetFullPath(root);
		string? realRoot = RealPath(fullRoot);
		string? path = RealPath(Path.GetFullPath(Path.Combine(fullRoot, reference)));
		if (realRoot is null || path is null)
		{
			return null;
		}

		string below = Path.EndsInDirectorySeparator(realRoot) ? realRoot : realRoot + Path.DirectorySeparatorChar;
		return path.StartsWith(below, StringComparison.Ordinal) ? await ReadAsync(path, cancellationToken).ConfigureAwait(false) : null;
	}

	// The size is taken from what is read, not from what the file system reports.
	private static async ValueTask<string?> ReadAsync(string path, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[MAX_BYTES + 1];
		int length;
		FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, useAsync: true);
		await using (stream.ConfigureAwait(false))
		{
			length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
		}

		if (length > MAX_BYTES)
		{
			return null;
		}

		ReadOnlySpan<byte> content = buffer.AsSpan(0, length);
		if (content.StartsWith(Encoding.UTF8.Preamble))
		{
			content = content[Encoding.UTF8.Preamble.Length..];
		}

		// One trailing line end, which editors and secret mounts leave
		if (content.EndsWith("\n"u8))
		{
			content = content[..^(content.EndsWith("\r\n"u8) ? 2 : 1)];
		}

		return Encoding.UTF8.GetString(content);
	}

	// The path with every link of it resolved, a linked folder in the middle included; null when the links do not end.
	private static string? RealPath(string fullPath)
	{
		string current = Path.GetPathRoot(fullPath)!;
		Stack<string> pending = new();
		Push(pending, fullPath[current.Length..]);
		int links = 0;

		while (pending.TryPop(out string? segment))
		{
			if (segment == ".")
			{
				continue;
			}

			if (segment == "..")
			{
				current = Path.GetDirectoryName(current) ?? current;
				continue;
			}

			string next = Path.Combine(current, segment);
			if (new FileInfo(next).LinkTarget is not { } target)
			{
				current = next;
				continue;
			}

			if (++links > MAX_LINKS)
			{
				return null;
			}

			if (Path.IsPathRooted(target))
			{
				current = Path.GetPathRoot(target)!;
				target = target[current.Length..];
			}

			Push(pending, target);
		}

		return current;
	}

	private static void Push(Stack<string> pending, string path)
	{
		string[] segments = path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
		for (int index = segments.Length - 1; index >= 0; index--)
		{
			pending.Push(segments[index]);
		}
	}
}
