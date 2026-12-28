// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>Workflow steps that work on the files of a worker, below configured roots.</summary>
public interface IFilesSteps
{
	/// <summary>Reads a file.</summary>
	/// <remarks>The content goes into the workflow history. A byte order mark is left out of the text; the size and digest are those of the file.</remarks>
	/// <param name="request">What to read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the content, size and digest.</returns>
	/// <exception cref="StepFailureException">The path is refused, the file cannot be read, it is larger than the inline or file limit, or it is not UTF-8 text and Base64 was not asked for.</exception>
	[Step(Name = "Files/Read", Version = "V1", Label = "Read a file",
		Description = "Returns the content of a small file as text or Base64.", ConnectionsMarked = true)]
	Task<FileReadResultV1> ReadV1Async(FileReadRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Writes a file.</summary>
	/// <remarks>
	/// The folder has to exist. A file that already holds the content is left as it is, also without <c>Overwrite</c>, so the step may run
	/// again. A replaced file keeps its Unix permissions.
	/// </remarks>
	/// <param name="request">What to write, and where.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the path, size and digest.</returns>
	/// <exception cref="StepFailureException">The path is refused, not exactly one content is given, the content passes the limit, or the file holds other content and may not be replaced.</exception>
	[Step(Name = "Files/Write", Version = "V1", Label = "Write a file",
		Description = "Writes text or Base64 bytes to a file, all or nothing.", ConnectionsMarked = true)]
	Task<FileWriteResultV1> WriteV1Async(FileWriteRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Copies a file.</summary>
	/// <remarks>Takes a file, not a folder. The destination gets the Unix permissions of the source and appears only when it is complete.</remarks>
	/// <param name="request">The source and the destination.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the destination and whether it already held the content.</returns>
	/// <exception cref="StepFailureException">A path is refused, the source cannot be read or passes the limit, or the destination holds other content and may not be replaced.</exception>
	[Step(Name = "Files/Copy", Version = "V1", Label = "Copy a file",
		Description = "Copies a file.", ConnectionsMarked = true)]
	Task<FileTransferResultV1> CopyV1Async(FileTransferRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Moves a file.</summary>
	/// <remarks>
	/// Takes a file, not a folder or a link. The content is copied and the source is removed once the destination is complete; the
	/// destination gets the Unix permissions of the source. A run that finds the source gone and the destination there succeeds.
	/// </remarks>
	/// <param name="request">The source and the destination.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the destination and whether the move was already done.</returns>
	/// <exception cref="StepFailureException">A path is refused, neither file exists, the source is a link or passes the limit, both paths name one file, or the destination holds other content and may not be replaced.</exception>
	[Step(Name = "Files/Move", Version = "V1", Label = "Move a file",
		Description = "Moves or renames a file.", ConnectionsMarked = true)]
	Task<FileTransferResultV1> MoveV1Async(FileTransferRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Deletes a file or folder.</summary>
	/// <remarks>A link is removed, never what it leads to. A configured root, and a folder that holds one, is never removed.</remarks>
	/// <param name="request">What to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether something was deleted.</returns>
	/// <exception cref="StepFailureException">The path is refused or is a root, the folder is not empty and the request is not recursive, or the path is missing and that is not ignored.</exception>
	[Step(Name = "Files/Delete", Version = "V1", Label = "Delete a file or folder",
		Description = "Deletes a file, a link or a folder.", ConnectionsMarked = true)]
	Task<FileDeleteResultV1> DeleteV1Async(FileDeleteRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Lists a folder.</summary>
	/// <remarks>
	/// <c>Pattern</c> matches names, with <c>*</c> and <c>?</c>. A link is listed with size 0 and not entered. The order is that of the
	/// file system.
	/// </remarks>
	/// <param name="request">Which folder, and how.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entries and whether there are more.</returns>
	/// <exception cref="StepFailureException">The path is refused, is not a folder, or the request is not usable.</exception>
	[Step(Name = "Files/List", Version = "V1", Label = "List a folder",
		Description = "Lists the files and folders of a folder.", ConnectionsMarked = true)]
	Task<FileListResultV1> ListV1Async(FileListRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Computes the digest of a file.</summary>
	/// <param name="request">The file and the hash.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the digest and size.</returns>
	/// <exception cref="StepFailureException">The path is refused, or the file cannot be read or passes the limit.</exception>
	[Step(Name = "Files/Hash", Version = "V1", Label = "Hash a file",
		Description = "Computes the SHA-2 digest of a file.", ConnectionsMarked = true)]
	Task<FileHashResultV1> HashV1Async(FileHashRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Packs files into an archive.</summary>
	/// <remarks>
	/// <para>
	/// A file is stored under its name and a folder under its name with its content. Links inside a folder are left out. The
	/// destination must not be a source or lie inside one.
	/// </para>
	/// <para>
	/// Files and folders both count as entries, <c>EntryCount</c> counts the files. The contents together and the archive itself
	/// stay within the file limit. The archive gets no Unix permission that one of its sources does not give.
	/// </para>
	/// </remarks>
	/// <param name="request">What to pack, and where.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the archive, its entry count and size.</returns>
	/// <exception cref="StepFailureException">A path is refused, the sources do not suit the format or share a name, a name holds a backslash or a colon, a limit is passed, or the destination is part of a source or exists and may not be replaced.</exception>
	[Step(Name = "Files/Archive", Version = "V1", Label = "Pack files",
		Description = "Packs files and folders into a zip, tar, tar.gz or gzip file.", ConnectionsMarked = true)]
	Task<FileArchiveResultV1> ArchiveV1Async(FileArchiveRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Unpacks an archive.</summary>
	/// <remarks>
	/// <para>
	/// The archive is taken to be hostile. Only files and folders are unpacked. An entry name that is rooted or holds <c>..</c>, a
	/// backslash, a colon or a control character is refused on every platform, as are links, devices, encrypted entries, two entries
	/// for one place and names more than 128 folders deep.
	/// </para>
	/// <para>
	/// The files and folders together stay within the entry limit, the bytes that come out within the extraction limit and each file
	/// within the file limit. The archive is unpacked into a temporary folder first. Then every target is checked, so a link on the way
	/// to one, also one that stays within the roots, fails the step before the destination changes. A move that fails after that, as on
	/// a full disk, leaves the files already moved.
	/// </para>
	/// <para>
	/// The folder that holds the destination has to exist. With <c>Overwrite</c> an existing destination is used: files of the same name
	/// are replaced and keep their Unix permissions, and nothing else is deleted. A new file gets no Unix permission that the archive
	/// does not have; permissions stored in the archive are not applied.
	/// </para>
	/// </remarks>
	/// <param name="request">The archive and the destination.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the destination, the number of files and their size.</returns>
	/// <exception cref="StepFailureException">A path or a target is refused, the archive is cut off, unusable or holds an entry that is not allowed, a limit is passed, or the destination exists and may not be replaced.</exception>
	[Step(Name = "Files/Extract", Version = "V1", Label = "Unpack an archive",
		Description = "Unpacks a zip, tar, tar.gz or gzip file.", ConnectionsMarked = true)]
	Task<FileExtractResultV1> ExtractV1Async(FileExtractRequestV1 request, CancellationToken cancellationToken = default);
}
