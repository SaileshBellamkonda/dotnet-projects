// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.5, 6.6, 6.8, 6.9, 6.10 and 6.11; draft-ietf-secsh-filexfer-13
// sections 8.3 to 8.5 and 8.9. Every path is made absolute and checked before the file system sees any of them, then
// resolved, then put to the policies, and only then used. A path that cannot be resolved is put to them too, so that a
// denied one is answered as denied whether or not something is there.
internal sealed partial class SshSftpServerSession
{
	private const int MOST_COMPOSED_PATHS = 64;

	// The most names that are followed to say which rules a path that cannot be resolved falls under.
	private const int MOST_FOLLOWED = 256;
	private const byte NO_CHECK = 1;
	private const byte STAT_IF = 2;
	private const byte STAT_ALWAYS = 3;

	private ValueTask<string> ResolveForAsync(string path, bool followFinalLink, SshPathOperation operation, CancellationToken cancellationToken) =>
		AllowedAsync(access.Absolute(path), followFinalLink, [operation], cancellationToken);

	// Resolves an absolute path and asks leave for every use of it.
	private async ValueTask<string> AllowedAsync(
		string asked,
		bool followFinalLink,
		IReadOnlyList<SshPathOperation> uses,
		CancellationToken cancellationToken)
	{
		// The other process resolves the path where it is asked to do something with it.
		if (Forwarding is not null)
		{
			return asked;
		}

		string resolved;
		SortedSet<string> passed = new(StringComparer.Ordinal);

		try
		{
			resolved = await NotingPassedAsync(asked, followFinalLink, passed, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (IsRefusal(exception))
		{
			// Denied if the policies deny it; otherwise what the file system said stands.
			string judged = await FollowedAsync(asked, followFinalLink, cancellationToken).ConfigureAwait(false);
			await DemandPassedAsync(passed, reached: null, cancellationToken).ConfigureAwait(false);
			await DemandAllAsync(judged, uses, cancellationToken).ConfigureAwait(false);

			throw;
		}

		await DemandPassedAsync(passed, resolved, cancellationToken).ConfigureAwait(false);
		await DemandAllAsync(resolved, uses, cancellationToken).ConfigureAwait(false);

		return resolved;
	}

	// Resolves, and notes the folders a ".." can back out of. A file system of a consumer says only where a path ends, so
	// for one they are those of the path as written, up to its last "..".
	private async ValueTask<string> NotingPassedAsync(string asked, bool followFinalLink, SortedSet<string> passed, CancellationToken cancellationToken)
	{
		if ((files is SshSftpQuotaFileSystem counted ? counted.Inner : files) is ISshSftpPassedFolders telling)
		{
			return await telling.ResolvePathAsync(asked, followFinalLink, passed, cancellationToken).ConfigureAwait(false);
		}

		string[] names = [.. asked.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(static name => name != ".")];
		string reached = "/";

		for (int index = 0, last = Array.LastIndexOf(names, ".."); index < last; index++)
		{
			if (names[index] == "..")
			{
				reached = reached[..Math.Max(reached.LastIndexOf('/'), 1)];

				continue;
			}

			string next = $"{reached.TrimEnd('/')}/{names[index]}";

			try
			{
				reached = await files.ResolvePathAsync(next, followFinalLink: true, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (IsRefusal(exception))
			{
				reached = next;
			}
			_ = passed.Add(reached);
		}

		return await files.ResolvePathAsync(asked, followFinalLink, cancellationToken).ConfigureAwait(false);
	}

	// Backing out of a folder needs leave to look into it: without that, a path through a denied folder would tell what is
	// there. A folder above where the path ends is judged with the path. In ordinal order a folder comes before what is in it.
	private async ValueTask DemandPassedAsync(IEnumerable<string> passed, string? reached, CancellationToken cancellationToken)
	{
		foreach (string folder in passed)
		{
			if (folder == "/" || (reached is not null && (reached == folder || reached.StartsWith($"{folder}/", StringComparison.Ordinal))))
			{
				continue;
			}

			await access.DemandAsync(folder, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);
		}
	}

	// The path as far as it can be followed, and the rest as it is written.
	private async ValueTask<string> FollowedAsync(string asked, bool followFinalLink, CancellationToken cancellationToken)
	{
		string[] names = [.. asked.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(static name => name != ".")];
		string reached = "/";
		int followed = 0;

		for (; followed < Math.Min(names.Length, MOST_FOLLOWED); followed++)
		{
			try
			{
				string next = $"{reached.TrimEnd('/')}/{names[followed]}";
				reached = await files.ResolvePathAsync(next, followFinalLink || followed < names.Length - 1, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (IsRefusal(exception))
			{
				break;
			}
		}

		List<string> path = [.. reached.Split('/', StringSplitOptions.RemoveEmptyEntries)];

		foreach (string name in names.Skip(followed))
		{
			if (name != "..")
			{
				path.Add(name);
			}
			else if (path.Count > 0)
			{
				path.RemoveAt(path.Count - 1);
			}
		}

		return "/" + string.Join('/', path);
	}

	private static bool IsRefusal(Exception exception) =>
		exception is SshSftpException or UnauthorizedAccessException or IOException or NotSupportedException;

	private async ValueTask DemandAllAsync(string path, IReadOnlyList<SshPathOperation> uses, CancellationToken cancellationToken)
	{
		foreach (SshPathOperation use in uses)
		{
			await access.DemandAsync(path, use, cancellationToken).ConfigureAwait(false);
		}
	}

	// A new size changes the content, so it needs leave to write beside that to change attributes.
	private static SshPathOperation[] ChangeUses(SshSftpAttributes attributes)
	{
		if (attributes.Size > long.MaxValue)
		{
			throw Invalid(SshSftpStatusCode.InvalidParameter);
		}

		return attributes.Size is null
			? [SshPathOperation.ChangeAttributes]
			: [SshPathOperation.ChangeAttributes, SshPathOperation.Write];
	}

	private async ValueTask<SshSftpMessage> DescribeAsync(SshSftpPathMessage message, CancellationToken cancellationToken)
	{
		bool follow = message.Type == SshSftpPacketTypes.STAT;
		string path = await ResolveForAsync(message.Path, follow, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);

		return new SshSftpAttributesMessage(message.RequestId, (await DescribeAtAsync(path, follow, cancellationToken).ConfigureAwait(false)).Attributes);
	}

	// What is at a path that was resolved; where the path is forwarded, the other process follows a last link or not.
	private async ValueTask<SshSftpEntry> DescribeAtAsync(string path, bool followFinalLink, CancellationToken cancellationToken) =>
		Forwarding is { } other
			? await other.DescribeAsync(path, followFinalLink, cancellationToken).ConfigureAwait(false)
			: new SshSftpEntry(path, await files.GetAttributesAsync(path, cancellationToken).ConfigureAwait(false));

	private SshSftpRemoteFileSystem? Forwarding => files is SshSftpRemoteFileSystem { Forwards: true } other ? other : null;

	private async ValueTask<SshSftpMessage> ChangeAsync(SshSftpPathAttributesMessage message, CancellationToken cancellationToken)
	{
		string asked = access.Absolute(message.Path);
		string path = await AllowedAsync(asked, followFinalLink: true, ChangeUses(message.Attributes), cancellationToken).ConfigureAwait(false);
		await access.RecordAsync("set-attributes", path, cancellationToken).ConfigureAwait(false);
		// Gap SFT-G9.
		await files.SetAttributesAsync(path, message.Attributes, cancellationToken).ConfigureAwait(false);

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private async ValueTask<SshSftpMessage> MakeFolderAsync(SshSftpPathAttributesMessage message, CancellationToken cancellationToken)
	{
		string path = await ResolveForAsync(message.Path, followFinalLink: false, SshPathOperation.Create, cancellationToken).ConfigureAwait(false);
		await access.RecordAsync("make-directory", path, cancellationToken).ConfigureAwait(false);
		await files.CreateDirectoryAsync(path, message.Attributes, cancellationToken).ConfigureAwait(false);

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private async ValueTask<SshSftpMessage> RemoveAsync(SshSftpPathMessage message, CancellationToken cancellationToken)
	{
		string path = await ResolveForAsync(message.Path, followFinalLink: false, SshPathOperation.Delete, cancellationToken).ConfigureAwait(false);

		string action = message.Type == SshSftpPacketTypes.REMOVE ? "remove" : "remove-directory";
		await access.RecordAsync(action, path, cancellationToken).ConfigureAwait(false);

		if (message.Type == SshSftpPacketTypes.REMOVE)
		{
			await files.RemoveFileAsync(path, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await RemoveFolderAsync(path, cancellationToken).ConfigureAwait(false);
		}

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	// A temporary folder that is gone makes room for another.
	private async ValueTask RemoveFolderAsync(string path, CancellationToken cancellationToken)
	{
		await files.RemoveDirectoryAsync(path, cancellationToken).ConfigureAwait(false);
		_ = _temporary.Remove(path);
	}

	private async ValueTask<SshSftpMessage> RealPathAsync(SshSftpPathMessage message, CancellationToken cancellationToken)
	{
		if (message.ComposePaths.Count > MOST_COMPOSED_PATHS)
		{
			throw Invalid(SshSftpStatusCode.InvalidParameter);
		}

		string asked = message.Path;

		foreach (string further in message.ComposePaths)
		{
			// Checked each time, so that putting them together costs no more than a path may be long.
			asked = access.Absolute(further.StartsWith('/') || asked.Length == 0 ? further : $"{asked.TrimEnd('/')}/{further}");
		}

		// Version 6 reads a request that does not say what to check as one for no check (draft 13 section 8.9).
		byte check = message.RealPathControl == 0 && _version >= 6 ? NO_CHECK : message.RealPathControl;
		SshSftpEntry entry = check switch
		{
			NO_CHECK => Composed(asked, new SshSftpAttributes()),
			STAT_IF => await DescribedIfThereAsync(asked, cancellationToken).ConfigureAwait(false),
			STAT_ALWAYS => await DescribedAsync(asked, cancellationToken).ConfigureAwait(false),
			_ => new SshSftpEntry(
				Forwarding is { } other
					? await other.ResolvePathAsync(access.Absolute(asked), followFinalLink: true, cancellationToken).ConfigureAwait(false)
					: await ResolveForAsync(asked, followFinalLink: true, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false),
				new SshSftpAttributes()),
		};

		return new SshSftpNameMessage(message.RequestId, [entry], EndOfList: false);
	}

	// With "no check" the file system is not looked at, so no link is resolved and the policies have nothing to say.
	// A ".." stays, since only the file system knows where it leads after a link.
	private SshSftpEntry Composed(string asked, SshSftpAttributes attributes) => new(Tidy(access.Absolute(asked)), attributes);

	private async ValueTask<SshSftpEntry> DescribedAsync(string asked, CancellationToken cancellationToken)
	{
		string path = await ResolveForAsync(asked, followFinalLink: true, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);

		return await DescribeAtAsync(path, followFinalLink: true, cancellationToken).ConfigureAwait(false);
	}

	// What is missing, hidden or denied does not fail the request, and nothing about it is told.
	private async ValueTask<SshSftpEntry> DescribedIfThereAsync(string asked, CancellationToken cancellationToken)
	{
		try
		{
			return await DescribedAsync(asked, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is SshSftpException or UnauthorizedAccessException or IOException)
		{
			return Composed(asked, new SshSftpAttributes { Type = SshSftpFileType.Unknown });
		}
	}

	// The path without what never changes where it leads: empty parts and ".".
	private static string Tidy(string path) =>
		"/" + string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(static name => name != "."));

	private async ValueTask<SshSftpMessage> ReadLinkAsync(SshSftpPathMessage message, CancellationToken cancellationToken)
	{
		string path = await ResolveForAsync(message.Path, followFinalLink: false, SshPathOperation.Read, cancellationToken).ConfigureAwait(false);
		string target = await files.ReadLinkAsync(path, cancellationToken).ConfigureAwait(false);

		return new SshSftpNameMessage(message.RequestId, [new SshSftpEntry(target, new SshSftpAttributes())], EndOfList: false);
	}

	// Both paths are resolved and allowed before anything moves.
	private async ValueTask<SshSftpMessage> RenameAsync(SshSftpRenameMessage message, CancellationToken cancellationToken)
	{
		await RenameCheckedAsync(message.OldPath, message.NewPath, message.Options, cancellationToken).ConfigureAwait(false);

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private async ValueTask RenameCheckedAsync(string from, string to, SshSftpRenameOptions options, CancellationToken cancellationToken)
	{
		string oldAsked = access.Absolute(from);
		string newAsked = access.Absolute(to);
		// Atomic replaces what is there, and native leaves the file system to decide.
		SshPathOperation[] target = options == SshSftpRenameOptions.None
			? [SshPathOperation.Create]
			: [SshPathOperation.Create, SshPathOperation.Delete];
		string oldPath = await AllowedAsync(oldAsked, followFinalLink: false, [SshPathOperation.Delete], cancellationToken).ConfigureAwait(false);
		string newPath = await AllowedAsync(newAsked, followFinalLink: false, target, cancellationToken).ConfigureAwait(false);
		await access.RecordAsync("rename", oldPath, cancellationToken, newPath).ConfigureAwait(false);
		await files.RenameAsync(oldPath, newPath, options, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<SshSftpMessage> LinkAsync(SshSftpLinkMessage message, CancellationToken cancellationToken)
	{
		if (message.Symbolic)
		{
			// SFT-G6: some clients write SYMLINK the other way round. LINK, of version 6, is not in doubt. The paths are
			// put right before they are checked, so that the policies judge the name that is made.
			(string link, string target) = limits.SwapSymbolicLinkPaths && _version < 6
				? (message.TargetPath, message.LinkPath)
				: (message.LinkPath, message.TargetPath);
			await SymbolicLinkCheckedAsync(link, target, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await HardLinkCheckedAsync(message.LinkPath, message.TargetPath, cancellationToken).ConfigureAwait(false);
		}

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private async ValueTask SymbolicLinkCheckedAsync(string linkPath, string target, CancellationToken cancellationToken)
	{
		// What the link points to stays as the client wrote it. Resolution judges it when it is followed.
		SshSftpServerAccess.RefuseUnusable(target);
		string link = await ResolveForAsync(linkPath, followFinalLink: false, SshPathOperation.Create, cancellationToken).ConfigureAwait(false);
		await access.RecordAsync("symbolic-link", link, cancellationToken, target).ConfigureAwait(false);
		await files.CreateSymbolicLinkAsync(link, target, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask HardLinkCheckedAsync(string linkPath, string existingPath, CancellationToken cancellationToken)
	{
		string linkAsked = access.Absolute(linkPath);
		string existingAsked = access.Absolute(existingPath);

		// A further name reaches the same content, under whatever rules hold for that name.
		string existing = await AllowedAsync(
			existingAsked, followFinalLink: true, [SshPathOperation.Read, SshPathOperation.Write], cancellationToken).ConfigureAwait(false);
		string link = await AllowedAsync(linkAsked, followFinalLink: false, [SshPathOperation.Create], cancellationToken).ConfigureAwait(false);
		await access.RecordAsync("link", link, cancellationToken, existing).ConfigureAwait(false);
		await files.CreateHardLinkAsync(link, existing, cancellationToken).ConfigureAwait(false);
	}
}
