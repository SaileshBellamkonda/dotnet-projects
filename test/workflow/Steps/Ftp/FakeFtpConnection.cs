// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using FluentFTP.Exceptions;

using GoldBull.Workflow.Steps.Ftp.Internal;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Stands in for a signed-in FTP server that holds a tree in memory, with a current folder and links.</summary>
/// <remarks>Like the strictest servers it renames onto nothing and removes only an empty folder.</remarks>
internal sealed class FakeFtpConnection : IFtpConnection
{
	internal static readonly DateTime WRITTEN = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);

	// Path to content; a folder has none, and a link holds the path it leads to
	private readonly SortedDictionary<string, Node> _nodes = new(StringComparer.Ordinal);

	private string _current = "/";

	/// <summary>Gets or sets an error that every request on the session answers with.</summary>
	public Exception? Failure { get; set; }

	/// <summary>Gets or sets an error that the sign-in answers with.</summary>
	public Exception? SignInFailure { get; set; }

	/// <summary>Gets the settings of every sign-in.</summary>
	public List<FtpConnectionSettings> SignIns { get; } = [];

	public bool Disposed { get; private set; }

	/// <summary>Gets or sets whether the server has MLSD and MLST.</summary>
	public bool Describes { get; set; } = true;

	/// <summary>Gets or sets what happens after a folder has been listed.</summary>
	public Action<string>? Listed { get; set; }

	/// <summary>Gets or sets which renames, from a name to a destination, the server refuses.</summary>
	public Func<string, string, bool>? RefusesRename { get; set; }

	/// <summary>Gets or sets what happens just before a folder is created.</summary>
	public Action<string>? Creating { get; set; }

	/// <summary>Gets entries that every listing returns after those of the folder, such as a server makes up.</summary>
	public List<FtpRemoteEntry> AlsoListed { get; } = [];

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

	public void Remove(string path)
	{
		string name = Normal(path);
		foreach (string held in _nodes.Keys.Where(key => key == name || key.StartsWith(name + "/", StringComparison.Ordinal)).ToList())
		{
			_ = _nodes.Remove(held);
		}
	}

	public bool Holds(string path) => _nodes.ContainsKey(Normal(path));

	public string Text(string path) => Encoding.UTF8.GetString(_nodes[Normal(path)].Content);

	public IEnumerable<string> Paths => _nodes.Keys;

	public Task<FtpRemoteEntry?> FindAsync(string path, int maxSearched, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		string target = Resolve(path);
		FtpRemoteEntry? root = target == "/" ? new("/", IsDirectory: true, IsLink: false, 0, WRITTEN) : null;
		return Task.FromResult(_nodes.TryGetValue(target, out Node? node) ? Entry(target, node) : root);
	}

	public Task<string?> EnterAsync(string folder, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		string target = Resolve(folder);
		if (!IsFolder(target))
		{
			return Task.FromResult<string?>(null);
		}

		_current = target;
		return Task.FromResult<string?>(target);
	}

	public async IAsyncEnumerable<FtpRemoteEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		await Task.Yield();
		Check(cancellationToken);
		string folder = _current;
		foreach ((string name, Node node) in _nodes.Where(entry => Parent(entry.Key) == folder).ToList())
		{
			yield return Entry(name, node);
		}

		foreach (FtpRemoteEntry entry in AlsoListed)
		{
			yield return entry;
		}

		Listed?.Invoke(folder);
	}

	public Task<FtpRemoteEntry?> StatAsync(string name, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		Assert.True(Describes, "A server without MLST is not asked to describe an entry.");
		string path = In(_current, name);
		return Task.FromResult(_nodes.TryGetValue(path, out Node? node) ? Entry(path, node) : null);
	}

	public async Task DownloadAsync(string path, Stream destination, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		if (!_nodes.TryGetValue(Resolve(path), out Node? node) || node.IsDirectory)
		{
			throw Refusal("No such file.");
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
		return Task.FromResult<long?>(_nodes.TryGetValue(Resolve(path), out Node? node) ? node.Content.LongLength : null);
	}

	public Task DeleteAsync(FtpRemoteEntry listed, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		string name = In(_current, listed.Name);
		if (_nodes.Keys.Any(other => Parent(other) == name))
		{
			throw Refusal("The folder is not empty.");
		}

		return _nodes.Remove(name) ? Task.CompletedTask : throw Refusal("No such file.");
	}

	public Task RenameAsync(string name, string destination, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		if (RefusesRename?.Invoke(name, destination) == true)
		{
			throw Refusal("Rename refused.");
		}

		string from = In(_current, name);
		string to = destination.StartsWith("./", StringComparison.Ordinal)
			? In(_current, destination[2..])
			: In(Resolve(Parent(Normal(destination))), destination[(destination.LastIndexOf('/') + 1)..]);
		RequireFolder(Parent(to));
		if (_nodes.ContainsKey(to) || !_nodes.Remove(from, out Node? node))
		{
			throw Refusal("Rename refused.");
		}

		_nodes[to] = node;
		return Task.CompletedTask;
	}

	public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken)
	{
		Check(cancellationToken);
		Creating?.Invoke(path);
		string name = In(Resolve(Parent(Normal(path))), path[(path.LastIndexOf('/') + 1)..]);
		RequireFolder(Parent(name));
		if (_nodes.ContainsKey(name))
		{
			throw Refusal("The name is taken.");
		}

		_nodes[name] = new Node(IsDirectory: true, Content: [], Target: null);
		return Task.CompletedTask;
	}

	public ValueTask DisposeAsync()
	{
		Disposed = true;
		return ValueTask.CompletedTask;
	}

	private static FtpCommandException Refusal(string message) => new("550", message);

	private static string Normal(string path) => "/" + path.Trim('/');

	private static string Parent(string path) => Normal(path[..path.LastIndexOf('/')]);

	private static string In(string folder, string name) => Normal($"{folder.TrimEnd('/')}/{name}");

	private static FtpRemoteEntry Entry(string path, Node node)
		=> new(path[(path.LastIndexOf('/') + 1)..], node.IsDirectory, node.Target is not null, node.Content.Length, WRITTEN);

	// Follows the links of every part of a path; a path relative to the folder of the sign-in is one from the root here
	private string Resolve(string path)
	{
		string reached = "/";
		foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(static part => part != "."))
		{
			reached = In(reached, part);
			for (int hop = 0; hop < 8 && _nodes.TryGetValue(reached, out Node? node) && node.Target is not null; hop++)
			{
				reached = node.Target;
			}
		}

		return reached;
	}

	private bool IsFolder(string path) => path == "/" || (_nodes.TryGetValue(path, out Node? node) && node.IsDirectory);

	private void AddParents(string path)
	{
		for (string folder = Parent(Normal(path)); folder != "/"; folder = Parent(folder))
		{
			_ = _nodes.TryAdd(folder, new Node(IsDirectory: true, Content: [], Target: null));
		}
	}

	private void RequireFolder(string path)
	{
		if (!IsFolder(path))
		{
			throw Refusal("No such folder.");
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
