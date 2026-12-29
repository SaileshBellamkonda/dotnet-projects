// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Steps.Ftp;

// The folders and links, and the commands that work on them. Paths are absolute in the maps below
internal sealed partial class FakeFtpsServer
{
	private string _current = "/";
	private string? _renaming;

	/// <summary>Gets the folders; a folder that holds a file is there without being named here.</summary>
	public ConcurrentDictionary<string, bool> Folders { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the symbolic links and where each leads.</summary>
	public ConcurrentDictionary<string, string> Links { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets or sets a link that MLSD and MLST call a folder, as a server that follows links would.</summary>
	public string? LinkDescribedAsFolder { get; set; }

	/// <summary>Gets or sets what a listing sends instead of the entries of the folder.</summary>
	public Func<Stream, CancellationToken, Task>? Listing { get; set; }

	/// <summary>Gets or sets a command whose answer never ends.</summary>
	public string? EndlessReplyTo { get; set; }

	/// <summary>Gets or sets how many characters the answer to <c>PWD</c> carries beyond the folder.</summary>
	public int Padding { get; set; }

	/// <summary>Gets or sets a command that is refused whatever it names.</summary>
	public string? RefusedVerb { get; set; }

	/// <summary>Gets or sets the answer to <c>PWD</c>; <see langword="null"/> for one that names the current folder.</summary>
	public string? FolderReply { get; set; }

	private static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

	private static string Parent(string path) => path.LastIndexOf('/') is > 0 and var slash ? path[..slash] : "/";

	// The path of an argument, with no link followed
	private string Full(string argument)
	{
		string relative = argument.StartsWith("./", StringComparison.Ordinal) ? argument[2..] : argument;
		string full = relative.StartsWith('/') ? relative : $"{_current.TrimEnd('/')}/{relative}";
		return full.TrimEnd('/') is { Length: > 0 } trimmed ? trimmed : "/";
	}

	// The path with every link on the way followed, but for the last part
	private string Locate(string argument)
	{
		string full = Full(argument);
		return full == "/" ? full : $"{Resolve(Parent(full)).TrimEnd('/')}/{Name(full)}";
	}

	private string Resolve(string argument)
	{
		string reached = "/";
		foreach (string part in Full(argument).Split('/', StringSplitOptions.RemoveEmptyEntries))
		{
			reached = $"{reached.TrimEnd('/')}/{part}";
			for (int hop = 0; hop < 8 && Links.TryGetValue(reached, out string? target); hop++)
			{
				reached = target;
			}
		}

		return reached;
	}

	private bool IsFolder(string path)
		=> path == "/" || Folders.ContainsKey(path)
			|| Files.Keys.Concat(Folders.Keys).Concat(Links.Keys).Any(held => held.StartsWith(path + "/", StringComparison.Ordinal));

	private bool Exists(string path) => Links.ContainsKey(path) || Files.ContainsKey(path) || IsFolder(path);

	private IEnumerable<string> Children(string folder)
		=> Files.Keys.Concat(Folders.Keys).Concat(Links.Keys)
			.Where(held => held.StartsWith(folder.TrimEnd('/') + "/", StringComparison.Ordinal))
			.Select(held => $"{folder.TrimEnd('/')}/{held[(folder.TrimEnd('/').Length + 1)..].Split('/')[0]}")
			.Distinct(StringComparer.Ordinal)
			.Order(StringComparer.Ordinal);

	private string Facts(string path, string name)
	{
		if (Links.TryGetValue(path, out string? target))
		{
			return path == LinkDescribedAsFolder ? $"type=dir;modify=20260304050607; {name}" : $"type=OS.unix=slink:;size={target.Length}; {name}";
		}

		return Files.TryGetValue(path, out byte[]? content)
			? $"type=file;size={content.Length};modify=20260304050607; {name}"
			: $"type=dir;modify=20260304050607.123; {name}";
	}

	private string Line(string path)
	{
		if (Links.TryGetValue(path, out string? target))
		{
			return $"lrwxrwxrwx    1 ftp      ftp      {target.Length} Mar 04 05:06 {Name(path)} -> {target}";
		}

		return Files.TryGetValue(path, out byte[]? content)
			? $"-rw-r--r--    1 ftp      ftp      {content.Length} Mar 04  2026 {Name(path)}"
			: $"drwxr-xr-x    2 ftp      ftp      4096 Mar 04 05:06 {Name(path)}";
	}

	private async Task ListAsync(Stream data, bool facts, CancellationToken cancellationToken)
	{
		if (Listing is not null)
		{
			await Listing(data, cancellationToken).ConfigureAwait(false);
			return;
		}

		IEnumerable<string> lines = facts
			? [$"type=cdir; {_current}", "type=pdir; ..", .. Children(_current).Select(path => Facts(path, Name(path)))]
			: ["total 8", "drwxr-xr-x    2 ftp      ftp      4096 Mar 04 05:06 .", .. Children(_current).Select(Line)];
		await data.WriteAsync(Encoding.UTF8.GetBytes(string.Concat(lines.Select(static line => line + "\r\n"))), cancellationToken).ConfigureAwait(false);
	}

	// The answer to a command that needs no data connection
	private string Answer(string verb, string argument)
	{
		if (verb == EndlessReplyTo)
		{
			return "250 " + new string('a', 2 * 1024 * 1024);
		}

		if (verb == RefusedVerb)
		{
			return "550 refused";
		}

		switch (verb)
		{
			case "PWD":
				return FolderReply ?? $"257 \"{_current.Replace("\"", "\"\"", StringComparison.Ordinal)}\" is the current folder{new string('.', Padding)}";
			case "CWD" when IsFolder(Resolve(argument)):
				_current = Resolve(argument);
				return "250 done";
			case "MLST" when Exists(Locate(argument)):
				return $"250-Listing\r\n {Facts(Locate(argument), argument)}\r\n250 End";
			case "SIZE" when Files.TryGetValue(Resolve(argument), out byte[]? content):
				return SizeReply ?? $"213 {content.Length}";
			case "DELE" when Links.TryRemove(Locate(argument), out _) || Files.TryRemove(Locate(argument), out _):
				return "250 done";
			case "RMD" when Folders.ContainsKey(Locate(argument)) && !Children(Locate(argument)).Any():
				_ = Folders.TryRemove(Locate(argument), out _);
				return "250 done";
			case "RNFR" when Exists(Locate(argument)):
				_renaming = Locate(argument);
				return "350 go on";
			case "RNTO" when _renaming is not null:
				return Rename(_renaming, Locate(argument));
			case "MKD" when !Exists(Locate(argument)) && IsFolder(Parent(Locate(argument))):
				Folders[Locate(argument)] = true;
				return "257 created";
			case "CWD" or "MLST" or "SIZE" or "DELE" or "RMD" or "RNFR" or "MKD":
				return "550 refused";
			default:
				return "502 no";
		}
	}

	private string Rename(string from, string to)
	{
		_renaming = null;
		if (Links.TryRemove(from, out string? target))
		{
			Links[to] = target;
		}
		else if (Files.TryRemove(from, out byte[]? content))
		{
			_ = Links.TryRemove(to, out _);
			Files[to] = content;
		}
		else
		{
			return "550 refused";
		}

		return "250 done";
	}
}
