// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// A small file system with links behind the server seam, as a POSIX server behaves: links on the way to a name are followed, and
/// removing and renaming act on the name itself. A test can change the tree before any operation.
/// </summary>
internal sealed class FakeSftpTree : ISftpConnection
{
	/// <summary>The folder a relative path starts from.</summary>
	internal const string HOME = "/srv";

	// What is at each canonical path: "" for a folder, "=text" for a file, ">target" for a link
	private readonly SortedDictionary<string, string> _nodes = new(StringComparer.Ordinal) { [HOME] = string.Empty };

	/// <summary>Gets or sets what runs before each operation, with the name of the operation and the path it was asked for.</summary>
	public Action<string, string>? Before { get; set; }

	/// <summary>Gets the operations that changed something or tried to, in order.</summary>
	public List<string> Changes { get; } = [];

	/// <summary>Gets or sets a folder that holds endless entries.</summary>
	public string? Endless { get; set; }

	/// <summary>Gets how many entries of the endless folder were read.</summary>
	public int EndlessRead { get; private set; }

	public FakeSftpTree Folder(string path)
	{
		for (int slash = path.LastIndexOf('/'); slash > HOME.Length; slash = path.LastIndexOf('/', slash - 1))
		{
			_nodes.TryAdd(path[..slash], string.Empty);
		}

		_nodes[path] = string.Empty;
		return this;
	}

	public FakeSftpTree File(string path, string content = "content") => Put(path, "=" + content);

	public FakeSftpTree Link(string path, string target) => Put(path, ">" + target);

	public void Remove(string path)
	{
		foreach (string held in Below(path).Append(path).ToList())
		{
			_ = _nodes.Remove(held);
		}
	}

	public bool Has(string path) => _nodes.ContainsKey(path);

	public string? Content(string path) => _nodes.TryGetValue(path, out string? node) && node.StartsWith('=') ? node[1..] : null;

	public string? Target(string path) => _nodes.TryGetValue(path, out string? node) && node.StartsWith('>') ? node[1..] : null;

	public Task<SftpRemoteEntry?> FindAsync(string path, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Before?.Invoke("find", path);
		return Task.FromResult(Resolve(path) is { } found && _nodes.ContainsKey(found) ? Entry(found, Name(found)) : null);
	}

	public async IAsyncEnumerable<SftpRemoteEntry> ListAsync(string path, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		await Task.Yield();
		Before?.Invoke("list", path);
		if (Resolve(path) is not { } folder || !_nodes.TryGetValue(folder, out string? node) || node.Length != 0)
		{
			throw new SftpPathNotFoundException("No such file");
		}

		yield return Entry(folder, ".") with { FullName = $"{folder}/." };
		yield return Entry(folder, "..") with { FullName = $"{folder}/.." };
		if (folder == Endless)
		{
			while (EndlessRead < 1_000_000)
			{
				EndlessRead++;
				yield return new SftpRemoteEntry("more", $"{folder}/more", IsDirectory: false, IsLink: false, 1, FakeSftpConnection.WRITTEN);
			}
		}

		foreach (string child in Below(folder).Where(child => child.IndexOf('/', folder.Length + 1) < 0).ToList())
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (_nodes.ContainsKey(child))
			{
				yield return Entry(child, Name(child));
			}
		}
	}

	public Task DeleteAsync(SftpRemoteEntry listed, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Before?.Invoke("delete", listed.FullName);
		Changes.Add($"delete {listed.FullName}");
		string at = Named(listed.FullName);
		if (!_nodes.TryGetValue(at, out string? node))
		{
			throw new SftpPathNotFoundException("No such file");
		}

		// rmdir takes an empty folder only and no link, unlink takes no folder
		bool folder = listed is { IsDirectory: true, IsLink: false };
		if (folder != (node.Length == 0) || (folder && Below(at).Any()))
		{
			throw new SshException("Failure");
		}

		_ = _nodes.Remove(at);
		return Task.CompletedTask;
	}

	public Task RenameAsync(SftpRemoteEntry listed, string destination, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Before?.Invoke("rename", destination);
		Changes.Add($"rename {listed.FullName} {destination}");
		string from = Named(listed.FullName);
		string to = Named(destination);
		if (!_nodes.ContainsKey(from))
		{
			throw new SftpPathNotFoundException("No such file");
		}

		if (_nodes.ContainsKey(to))
		{
			throw new SshException("Failure");
		}

		foreach (string held in Below(from).Append(from).ToList())
		{
			_nodes[to + held[from.Length..]] = _nodes[held];
			_ = _nodes.Remove(held);
		}

		return Task.CompletedTask;
	}

	public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Before?.Invoke("mkdir", path);
		Changes.Add($"mkdir {path}");

		// SSH.NET resolves the whole path first, so a link that leads nowhere creates its target
		string at = Resolve(path) ?? throw new SftpPathNotFoundException("No such file");
		if (_nodes.ContainsKey(at) || !_nodes.TryGetValue(at[..at.LastIndexOf('/')], out string? above) || above.Length != 0)
		{
			throw new SshException("Failure");
		}

		_nodes[at] = string.Empty;
		return Task.CompletedTask;
	}

	public void Dispose()
	{
	}

	private FakeSftpTree Put(string path, string node)
	{
		_ = Folder(path[..path.LastIndexOf('/')]);
		_nodes[path] = node;
		return this;
	}

	private IEnumerable<string> Below(string folder)
		=> _nodes.Keys.Where(path => path.StartsWith(folder + "/", StringComparison.Ordinal));

	private SftpRemoteEntry Entry(string path, string name)
	{
		string node = _nodes[path];
		return new SftpRemoteEntry(
			name, path, node.Length == 0, node.StartsWith('>'), node.StartsWith('=') ? node.Length - 1 : 0, FakeSftpConnection.WRITTEN);
	}

	private static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

	// The place a name is at: its folder resolved, its last part as it is
	private string Named(string path)
	{
		int slash = path.LastIndexOf('/');
		string folder = Resolve(path[..slash]) ?? throw new SftpPathNotFoundException("No such file");
		return $"{folder}/{path[(slash + 1)..]}";
	}

	// Follows every link of a path, also the last; null for a link that goes round
	private string? Resolve(string path, int depth = 0)
	{
		string resolved = path.StartsWith('/') ? string.Empty : HOME;
		foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
		{
			if (part is ".")
			{
				continue;
			}

			if (part is "..")
			{
				resolved = resolved[..Math.Max(0, resolved.LastIndexOf('/'))];
				continue;
			}

			string next = $"{resolved}/{part}";
			if (Target(next) is { } target)
			{
				if (depth > 8 || Resolve(target.StartsWith('/') ? target : $"{resolved}/{target}", depth + 1) is not { } followed)
				{
					return null;
				}

				next = followed;
			}

			resolved = next;
		}

		return resolved;
	}
}
