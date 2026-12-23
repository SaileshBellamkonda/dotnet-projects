// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.5, 6.6, 6.8, 6.9, 6.10 and 6.11; draft-ietf-secsh-filexfer-13
// sections 8.3 to 8.5 and 8.9. Every path is made absolute and checked before the file system sees any of them, then
// resolved, then put to the policies, and only then used.
internal sealed partial class SshSftpServerSession
{
	private const int MOST_COMPOSED_PATHS = 64;
	private const byte NO_CHECK = 1;
	private const byte STAT_IF = 2;
	private const byte STAT_ALWAYS = 3;

	private async ValueTask<string> ResolveForAsync(string path, bool followFinalLink, SshPathOperation operation, CancellationToken cancellationToken)
	{
		string resolved = await files.ResolvePathAsync(access.Absolute(path), followFinalLink, cancellationToken).ConfigureAwait(false);
		await access.DemandAsync(resolved, operation, cancellationToken).ConfigureAwait(false);

		return resolved;
	}

	// A new size changes the content, so it needs leave to write beside that to change attributes.
	private async ValueTask DemandChangeAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken)
	{
		if (attributes.Size > long.MaxValue)
		{
			throw Invalid(SshSftpStatusCode.InvalidParameter);
		}

		await access.DemandAsync(path, SshPathOperation.ChangeAttributes, cancellationToken).ConfigureAwait(false);

		if (attributes.Size is not null)
		{
			await access.DemandAsync(path, SshPathOperation.Write, cancellationToken).ConfigureAwait(false);
		}
	}

	private async ValueTask<SshSftpMessage> DescribeAsync(SshSftpPathMessage message, CancellationToken cancellationToken)
	{
		bool follow = message.Type == SshSftpPacketTypes.STAT;
		string path = await ResolveForAsync(message.Path, follow, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);

		return new SshSftpAttributesMessage(message.RequestId, await files.GetAttributesAsync(path, cancellationToken).ConfigureAwait(false));
	}

	private async ValueTask<SshSftpMessage> ChangeAsync(SshSftpPathAttributesMessage message, CancellationToken cancellationToken)
	{
		string path = await files.ResolvePathAsync(access.Absolute(message.Path), followFinalLink: true, cancellationToken).ConfigureAwait(false);
		await DemandChangeAsync(path, message.Attributes, cancellationToken).ConfigureAwait(false);
		await files.SetAttributesAsync(path, message.Attributes, cancellationToken).ConfigureAwait(false);

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private async ValueTask<SshSftpMessage> MakeFolderAsync(SshSftpPathAttributesMessage message, CancellationToken cancellationToken)
	{
		string path = await ResolveForAsync(message.Path, followFinalLink: false, SshPathOperation.Create, cancellationToken).ConfigureAwait(false);
		await files.CreateDirectoryAsync(path, message.Attributes, cancellationToken).ConfigureAwait(false);

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private async ValueTask<SshSftpMessage> RemoveAsync(SshSftpPathMessage message, CancellationToken cancellationToken)
	{
		string path = await ResolveForAsync(message.Path, followFinalLink: false, SshPathOperation.Delete, cancellationToken).ConfigureAwait(false);

		if (message.Type == SshSftpPacketTypes.REMOVE)
		{
			await files.RemoveFileAsync(path, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await files.RemoveDirectoryAsync(path, cancellationToken).ConfigureAwait(false);
		}

		return Status(message.RequestId, SshSftpStatusCode.Ok);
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
				await ResolveForAsync(asked, followFinalLink: true, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false),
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

		return new SshSftpEntry(path, await files.GetAttributesAsync(path, cancellationToken).ConfigureAwait(false));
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
		string oldPath = await files.ResolvePathAsync(oldAsked, followFinalLink: false, cancellationToken).ConfigureAwait(false);
		string newPath = await files.ResolvePathAsync(newAsked, followFinalLink: false, cancellationToken).ConfigureAwait(false);
		await access.DemandAsync(oldPath, SshPathOperation.Delete, cancellationToken).ConfigureAwait(false);
		await access.DemandAsync(newPath, SshPathOperation.Create, cancellationToken).ConfigureAwait(false);

		// Atomic replaces what is there, and native leaves the file system to decide.
		if (options != SshSftpRenameOptions.None)
		{
			await access.DemandAsync(newPath, SshPathOperation.Delete, cancellationToken).ConfigureAwait(false);
		}

		await files.RenameAsync(oldPath, newPath, options, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<SshSftpMessage> LinkAsync(SshSftpLinkMessage message, CancellationToken cancellationToken)
	{
		if (message.Symbolic)
		{
			await SymbolicLinkCheckedAsync(message.LinkPath, message.TargetPath, cancellationToken).ConfigureAwait(false);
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
		await files.CreateSymbolicLinkAsync(link, target, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask HardLinkCheckedAsync(string linkPath, string existingPath, CancellationToken cancellationToken)
	{
		string linkAsked = access.Absolute(linkPath);
		string existing = await files.ResolvePathAsync(access.Absolute(existingPath), followFinalLink: true, cancellationToken).ConfigureAwait(false);
		string link = await files.ResolvePathAsync(linkAsked, followFinalLink: false, cancellationToken).ConfigureAwait(false);

		// A further name reaches the same content, under whatever rules hold for that name.
		await access.DemandAsync(existing, SshPathOperation.Read, cancellationToken).ConfigureAwait(false);
		await access.DemandAsync(existing, SshPathOperation.Write, cancellationToken).ConfigureAwait(false);
		await access.DemandAsync(link, SshPathOperation.Create, cancellationToken).ConfigureAwait(false);
		await files.CreateHardLinkAsync(link, existing, cancellationToken).ConfigureAwait(false);
	}
}
