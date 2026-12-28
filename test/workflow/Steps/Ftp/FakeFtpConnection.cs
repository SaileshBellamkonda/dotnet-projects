// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow.Steps.Ftp.Internal;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Stands in for a signed-in FTP server that holds a tree in memory.</summary>
/// <remarks>Like the strictest servers it renames onto nothing and removes only an empty folder.</remarks>
internal sealed class FakeFtpConnection : IFtpConnection
{
	internal static readonly DateTime WRITTEN = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);

	// Path to content; a folder has none, and a link holds the path it leads to
	private readonly SortedDictionary<string, Node> _nodes = new(StringComparer.Ordinal);

	/// <summary>Gets or sets an error that every request on the session answers with.</summary>
	public Exception? Failure { get; set; }

	/// <summary>Gets or sets an error that the sign-in answers with.</summary>
	public Exception? SignInFailure { get; set; }

	/// <summary>Gets the settings of every sign-in.</summary>
	public List<FtpConnectionSettings> SignIns { get; } = [];

	public bool Disposed { get; private set; }

	public Task<IFtpConnection> ConnectAsync(FtpConnectionSettings settings, CancellationToken cancellationToken)
	{
		SignIns.Add(settings);
		return SignInFailure is null ? Task.FromResult<IFtpConnection>(this) : Task.FromException<IFtpConnection>(SignInFailure);
	}

	public FakeFtpConnection Folder(string path)
	{
		AddParents(path);
		_nodes[Normal(path)] = new Node(IsDirectory: true, Content: [], Target: null);
		return this;
	}

	public FakeFtpConnection File(string path, string content = "content")
	{
		AddParents(path);
		_nodes[Normal(path)] = new Node(IsDirectory: false, Encoding.UTF8.GetBytes(content), Target: null);
		return this;
	}

	public FakeFtpConnection Link(string path, string target)
	{
		AddParents(path);
		_nodes[Normal(path)] = new Node(IsDirectory: false, Content: [], Normal(target));
		return this;
	}

	public bool Holds(string path) => _nodes.ContainsKey(Normal(path));

	public string Text(string path) => Encoding.UTF8.GetString(_nodes[Normal(path)].Content);

	public Task<FtpRemoteEntry?> FindAsync(string path, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		string name = Normal(path);
		FtpRemoteEntry? root = name == "/" ? new("/", "/", IsDirectory: true, IsLink: false, 0, WRITTEN) : null;
		return Task.FromResult(_nodes.TryGetValue(name, out Node? node) ? Entry(name, node) : root);
	}

	public async IAsyncEnumerable<FtpRemoteEntry> ListAsync(string path, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		await Task.Yield();
		Check(cancellationToken);
		string folder = Normal(path);
		foreach ((string name, Node node) in _nodes.Where(entry => Parent(entry.Key) == folder).ToList())
		{
			yield return Entry(name, node);
		}
	}

	public async Task DownloadAsync(string path, Stream destination, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		if (!_nodes.TryGetValue(Normal(path), out Node? node) || node.IsDirectory)
		{
			throw new IOException("550 No such file.");
		}

		await destination.WriteAsync(node.Content, cancellationToken).ConfigureAwait(false);
	}

	public async Task UploadAsync(Stream source, string path, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		RequireFolder(Parent(Normal(path)));
		using MemoryStream content = new();
		await source.CopyToAsync(content, cancellationToken).ConfigureAwait(false);
		_nodes[Normal(path)] = new Node(IsDirectory: false, content.ToArray(), Target: null);
	}

	public Task<long?> SizeAsync(string path, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		return Task.FromResult<long?>(_nodes.TryGetValue(Normal(path), out Node? node) ? node.Content.LongLength : null);
	}

	public Task DeleteAsync(FtpRemoteEntry listed, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		string name = Normal(listed.FullName);
		if (_nodes.Keys.Any(other => Parent(other) == name))
		{
			throw new IOException("550 The folder is not empty.");
		}

		return _nodes.Remove(name) ? Task.CompletedTask : throw new IOException("550 No such file.");
	}

	public Task RenameAsync(FtpRemoteEntry listed, string destination, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		string from = Normal(listed.FullName);
		string to = Normal(destination);
		RequireFolder(Parent(to));
		if (_nodes.ContainsKey(to) || !_nodes.Remove(from, out Node? node))
		{
			throw new IOException("550 Rename refused.");
		}

		_nodes[to] = node;
		return Task.CompletedTask;
	}

	public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		string name = Normal(path);
		RequireFolder(Parent(name));
		if (_nodes.ContainsKey(name))
		{
			throw new IOException("550 The name is taken.");
		}

		_nodes[name] = new Node(IsDirectory: true, Content: [], Target: null);
		return Task.CompletedTask;
	}

	public ValueTask DisposeAsync()
	{
		Disposed = true;
		return ValueTask.CompletedTask;
	}

	private static string Normal(string path) => "/" + path.Trim('/');

	private static string Parent(string path) => Normal(path[..path.LastIndexOf('/')]);

	private static FtpRemoteEntry Entry(string name, Node node)
		=> new(name[(name.LastIndexOf('/') + 1)..], name, node.IsDirectory, node.Target is not null, node.Content.Length, WRITTEN);

	private void AddParents(string path)
	{
		for (string folder = Parent(Normal(path)); folder != "/"; folder = Parent(folder))
		{
			_ = _nodes.TryAdd(folder, new Node(IsDirectory: true, Content: [], Target: null));
		}
	}

	private void RequireFolder(string path)
	{
		if (path != "/" && !(_nodes.TryGetValue(path, out Node? node) && node.IsDirectory))
		{
			throw new IOException("550 No such folder.");
		}
	}

	private void Check(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (Failure is not null)
		{
			throw Failure;
		}
	}

	private sealed record Node(bool IsDirectory, byte[] Content, string? Target);
}
