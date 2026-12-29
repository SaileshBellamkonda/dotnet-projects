// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.2, 6.10 and 6.11. Paths are walked here name by name, so that
// ".." means what it means on the disk, after a link has been followed, and nothing leads above "/".
internal sealed partial class SshSftpLocalFileSystem
{
	private const string PARENT = "..";
	private const int MOST_LINKS = 40;
	private const int DEEPEST = 256;
	private const int MOST_STEPS = 4096;

	public ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(path);

		return ValueTask.FromResult(Walk(new Stack<string>(Split(path).Reverse()), followFinalLink, passed: null, cancellationToken));
	}

	public ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, ISet<string> passed, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(passed);

		Stack<string> pending = new(Split(path).Reverse());
		bool backed = pending.Contains(PARENT);

		try
		{
			return ValueTask.FromResult(Walk(pending, followFinalLink, passed, cancellationToken));
		}
		finally
		{
			// A link may bring a ".." of its own, gone from what is pending once it was taken.
			if (!backed && !passed.Contains(PARENT))
			{
				passed.Clear();
			}
			else
			{
				_ = passed.Remove(PARENT);
			}
		}
	}

	// What is passed holds PARENT besides, as a mark, when a link brought one.
	private string Walk(Stack<string> pending, bool followFinalLink, ISet<string>? passed, CancellationToken cancellationToken)
	{
		List<string> done = [];
		int links = 0;

		for (int step = 0; pending.TryPop(out string? name); step++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (step >= MOST_STEPS || done.Count >= DEEPEST)
			{
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidFilename);
			}

			if (name == PARENT)
			{
				if (done.Count == 0)
				{
					throw SshSftpDiskFailure.Denied();
				}

				done.RemoveAt(done.Count - 1);

				continue;
			}

			Require(name);
			string[] here = [.. done, name];
			SshSftpDiskItem? item = disk.Find(here);
			bool last = pending.Count == 0;

			if (item is { IsLink: true } && (!last || followFinalLink))
			{
				if (++links > MOST_LINKS)
				{
					throw SshSftpDiskFailure.Of(SshSftpStatusCode.LinkLoop);
				}

				_ = passed?.Add(Join(here));
				Follow(disk.ReadLink(here), pending, done);

				if (pending.Contains(PARENT))
				{
					_ = passed?.Add(PARENT);
				}

				continue;
			}

			if (!last && item?.Attributes.Type != SshSftpFileType.Directory)
			{
				_ = passed?.Add(Join(here));

				// What is missing can be no link, so the rest is judged as it is written.
				RequireBelowRoot(done.Count + 1, pending);

				throw SshSftpDiskFailure.Of(item is null ? SshSftpStatusCode.NoSuchFile : SshSftpStatusCode.NotADirectory);
			}

			done.Add(item?.Name ?? name);
			_ = passed?.Add(Join(done));
		}

		return Join(done);
	}

	public ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default)
	{
		string[] names = Below(path);
		string target = disk.ReadLink(names);

		// A path of the host is never told. A target below the folder is told as the client names it.
		if (disk.IsRooted(target))
		{
			string[] below = disk.BelowRoot(target) ?? throw SshSftpDiskFailure.Denied();
			RequireBelowRoot(0, below);

			return ValueTask.FromResult(Join(below));
		}

		string relative = target.Replace(Path.DirectorySeparatorChar, '/');
		RequireBelowRoot(names.Length - 1, Split(relative));

		return ValueTask.FromResult(relative);
	}

	public ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(targetPath);
		string[] names = Below(linkPath);

		if (targetPath.Length == 0)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.NoSuchFile);
		}

		if (targetPath.Contains('\0', StringComparison.Ordinal))
		{
			throw SshSftpDiskFailure.Denied();
		}

		string target;

		// A target that starts at "/" means the folder, as it does everywhere else.
		if (targetPath[0] == '/')
		{
			string[] below = [.. Split(targetPath)];
			RequireBelowRoot(0, below);

			// A part the system reads as more than one name would lead other programs elsewhere.
			foreach (string name in below.Where(static name => name != PARENT))
			{
				Require(name);
			}

			target = disk.RootedTarget(below);
		}
		else
		{
			target = disk.RelativeTarget(targetPath);
		}

		disk.MakeSymbolicLink(names, target);

		return ValueTask.CompletedTask;
	}

	private static IEnumerable<string> Split(string path) =>
		path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(static name => name != ".");

	private static string Join(IEnumerable<string> names) => ROOT + string.Join('/', names);

	// Fails when the names, read as written from a depth below the folder, go above it at any point.
	private static void RequireBelowRoot(int depth, IEnumerable<string> names)
	{
		foreach (string name in names)
		{
			depth += name == PARENT ? -1 : 1;

			if (depth < 0)
			{
				throw SshSftpDiskFailure.Denied();
			}
		}
	}

	private void Follow(string target, Stack<string> pending, List<string> done)
	{
		IEnumerable<string> names;

		if (disk.IsRooted(target))
		{
			names = disk.BelowRoot(target) ?? throw SshSftpDiskFailure.Denied();
			done.Clear();
		}
		else
		{
			names = Split(target.Replace(Path.DirectorySeparatorChar, '/'));
		}

		foreach (string name in names.Reverse())
		{
			pending.Push(name);
		}
	}

	private void Require(string name)
	{
		if (name.Contains('\0', StringComparison.Ordinal) || !disk.IsNameAllowed(name))
		{
			throw SshSftpDiskFailure.Denied();
		}
	}

	// The names of a resolved path; anything else is refused, whoever asks.
	private string[] Names(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		if (path.Length == 0 || path[0] != '/')
		{
			throw SshSftpDiskFailure.Denied();
		}

		if (path == ROOT)
		{
			return [];
		}

		string[] names = path[1..].Split('/');

		foreach (string name in names)
		{
			if (name is "" or "." or PARENT)
			{
				throw SshSftpDiskFailure.Denied();
			}

			Require(name);
		}

		return names;
	}

	// The names of what lies below the folder; the folder itself is not to be removed, renamed or opened as a file.
	private string[] Below(string path) => Names(path) is { Length: > 0 } names ? names : throw SshSftpDiskFailure.Denied();
}
