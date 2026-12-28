// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using FluentFTP;
using FluentFTP.Exceptions;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

// Folders and what is in them. The commands are sent here as they are: the path methods of the library change some names before they send them
internal sealed partial class FluentFtpConnection
{
	// The folder the session began in, which a relative path is read from
	private string _home = "/";

	/// <inheritdoc/>
	public bool Describes => _client.HasFeature(FtpCapability.MLST);

	/// <inheritdoc/>
	public async Task<FtpRemoteEntry?> FindAsync(string path, int maxSearched, CancellationToken cancellationToken)
	{
		string target = Absolute(path);
		string name = NameOf(target);
		if (await EnterAsync(target, cancellationToken).ConfigureAwait(false) is { } folder)
		{
			FtpRemoteEntry? described = Describes ? await DescribeAsync(folder, cancellationToken).ConfigureAwait(false) : null;
			return new FtpRemoteEntry(name, IsDirectory: true, IsLink: false, 0, described?.ModifiedUtc);
		}

		if (Describes)
		{
			FtpRemoteEntry? found = await DescribeAsync(target, cancellationToken).ConfigureAwait(false);
			if (found is not { IsLink: true })
			{
				return found is null ? null : found with { Name = name };
			}

			// A link that leads to no folder: SIZE follows it, and answers for a file only
			return await SizeAsync(target, cancellationToken).ConfigureAwait(false) is { } followed
				? new FtpRemoteEntry(name, IsDirectory: false, IsLink: false, followed, ModifiedUtc: null)
				: null;
		}

		return await SizeAsync(target, cancellationToken).ConfigureAwait(false) is { } size
			? new FtpRemoteEntry(name, IsDirectory: false, IsLink: false, size, ModifiedUtc: null)
			: await SearchAsync(target, maxSearched, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<string?> EnterAsync(string folder, CancellationToken cancellationToken)
	{
		FtpReply reply = await SendAsync("CWD", Absolute(folder), cancellationToken).ConfigureAwait(false);
		if (!reply.Success)
		{
			// A permanent refusal says that there is no such folder; anything else is no answer to the question
			return reply.Type == FtpResponseType.PermanentNegativeCompletion ? null : throw new FtpCommandException(reply);
		}

		return await CurrentFolderAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async IAsyncEnumerable<FtpRemoteEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		bool described = Describes;

		// Without a path, so that the server lists the folder it is in and reads no name as an option or a pattern
		FtpDataStream data = await WithinIdleTimeAsync(
			token => _client.OpenListingAsync(described ? "MLSD" : "LIST -a", token), cancellationToken).ConfigureAwait(false);
		bool closed = false;
		try
		{
			await foreach (string line in FtpListing.ReadLinesAsync(data, _client.Encoding, cancellationToken).ConfigureAwait(false))
			{
				FtpRemoteEntry? entry = described ? FtpListing.ParseFacts(line) : FtpListing.ParseUnix(line);
				if (entry is { Name: not ("." or "..") })
				{
					yield return entry;
				}
			}

			await CompleteAsync(data, cancellationToken).ConfigureAwait(false);
			closed = true;
		}
		finally
		{
			// A listing that is not read to its end leaves the reply unread; the caller then asks nothing else
			if (!closed)
			{
				// A goodbye would only wait for the reply that is left unread
				_client.Config.DisconnectWithQuit = false;
				await data.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <inheritdoc/>
	public async Task<FtpRemoteEntry?> StatAsync(string name, CancellationToken cancellationToken)
		=> await DescribeAsync(Here(name), cancellationToken).ConfigureAwait(false) is { } found ? found with { Name = name } : null;

	/// <inheritdoc/>
	public async Task DeleteAsync(FtpRemoteEntry listed, CancellationToken cancellationToken)
	{
		string verb = listed is { IsDirectory: true, IsLink: false } ? "RMD" : "DELE";
		Require(await SendAsync(verb, Here(listed.Name), cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc/>
	public async Task RenameAsync(string name, string destination, CancellationToken cancellationToken)
	{
		FtpReply ready = await SendAsync("RNFR", Here(name), cancellationToken).ConfigureAwait(false);
		if (ready.Type != FtpResponseType.PositiveIntermediate)
		{
			throw new FtpCommandException(ready);
		}

		Require(await SendAsync("RNTO", destination, cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc/>
	public async Task CreateDirectoryAsync(string path, CancellationToken cancellationToken)
		=> Require(await SendAsync("MKD", Absolute(path), cancellationToken).ConfigureAwait(false));

	// "./" keeps a server from reading a name that begins with a space or a dash as something else
	private static string Here(string name) => "./" + name;

	private static string NameOf(string path) => path[(path.TrimEnd('/').LastIndexOf('/') + 1)..].TrimEnd('/');

	private static void Require(FtpReply reply)
	{
		if (!reply.Success)
		{
			throw new FtpCommandException(reply);
		}
	}

	private string Absolute(string path)
		=> path.StartsWith('/') || !_home.StartsWith('/')
			? path
			: path is "." ? _home : $"{_home.TrimEnd('/')}/{path}";

	// A line break in an argument would start another command
	private Task<FtpReply> SendAsync(string verb, string argument, CancellationToken cancellationToken)
		=> argument.Any(char.IsControl)
			? throw new InvalidOperationException("A path with a control character is not sent to the server.")
			: _client.Execute($"{verb} {argument}", cancellationToken);

	// The library assumes that CWD leads where it says, so the server is asked: it names the folder that a link led to
	private async Task<string> CurrentFolderAsync(CancellationToken cancellationToken)
	{
		FtpReply reply = await _client.Execute("PWD", cancellationToken).ConfigureAwait(false);
		Require(reply);
		int first = reply.Message.IndexOf('"', StringComparison.Ordinal);
		int last = reply.Message.LastIndexOf('"');
		if (last <= first)
		{
			throw new InvalidOperationException("The server does not say which folder is the current one.");
		}

		string folder = reply.Message[(first + 1)..last].Replace("\"\"", "\"", StringComparison.Ordinal).TrimEnd('/');
		return folder.Length == 0 ? "/" : folder;
	}

	// MLST, which describes a link as a link
	private async Task<FtpRemoteEntry?> DescribeAsync(string path, CancellationToken cancellationToken)
	{
		FtpReply reply = await SendAsync("MLST", path, cancellationToken).ConfigureAwait(false);
		if (!reply.Success)
		{
			// 550 is the answer for a path that leads nowhere
			return reply.Code == "550" ? null : throw new FtpCommandException(reply);
		}

		string facts = Array.Find(reply.InfoMessages.Split('\n'), static line => line.Contains("type=", StringComparison.OrdinalIgnoreCase))
			?? throw new InvalidOperationException("The server describes a path without saying what it is.");
		return FtpListing.ParseFacts(facts.TrimStart().TrimEnd('\r'));
	}

	// Without MLST and without a size, only the listing of the folder says whether something is there
	private async Task<FtpRemoteEntry?> SearchAsync(string target, int maxSearched, CancellationToken cancellationToken)
	{
		string trimmed = target.TrimEnd('/');
		int slash = trimmed.LastIndexOf('/');
		if (slash < 0 || await EnterAsync(slash == 0 ? "/" : trimmed[..slash], cancellationToken).ConfigureAwait(false) is null)
		{
			return null;
		}

		string name = trimmed[(slash + 1)..];
		FtpRemoteEntry? match = null;
		int visited = 0;
		await foreach (FtpRemoteEntry entry in ListAsync(cancellationToken).ConfigureAwait(false))
		{
			if (++visited > maxSearched)
			{
				throw FtpSteps.NotAmongFirst(name, maxSearched);
			}

			if (string.Equals(entry.Name, name, StringComparison.Ordinal))
			{
				match = entry;
			}
		}

		// A link that got here leads to no folder and to no file with a size
		return match is { IsLink: false } ? match : null;
	}
}
