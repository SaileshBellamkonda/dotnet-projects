// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Defines SFTP file transfer step methods for workflows.
/// </summary>
/// <remarks>
/// <para>
/// Provides file upload, download, listing, existence tests, moves, deletes and folder creation over SFTP, using the same connection target and credential resolution as
/// <see cref="ISshSteps"/>. The primary transfer path streams directly between the remote host and a path on the
/// worker's filesystem, keeping file content out of the workflow history; an inline, hard-capped base64 escape
/// hatch is available for small payloads. See <see cref="SftpUploadRequestV1"/> and
/// <see cref="SftpDownloadRequestV1"/> for the exact contract.
/// </para>
/// <para>
/// When registered with a service key, the runtime step name is prefixed with that key (for example,
/// <c>"Jumpbox/Sftp/Upload"</c>), matching the registration described on <see cref="ISshSteps"/>.
/// </para>
/// </remarks>
/// <seealso cref="ISshSteps"/>
/// <seealso cref="SftpTransferResultV1"/>
public interface ISftpSteps
{
	/// <summary>
	/// Uploads a file to a remote host over SFTP.
	/// </summary>
	/// <param name="request">The upload request, specifying the source content and destination path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SftpTransferResultV1"/> describing the completed transfer.
	/// </returns>
	[Step(Name = "Sftp/Upload", Version = "V1")]
	Task<SftpTransferResultV1> UploadV1Async(SftpUploadRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Downloads a file from a remote host over SFTP.
	/// </summary>
	/// <param name="request">The download request, specifying the source path and destination.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SftpTransferResultV1"/> describing the completed transfer.
	/// </returns>
	[Step(Name = "Sftp/Download", Version = "V1")]
	Task<SftpTransferResultV1> DownloadV1Async(SftpDownloadRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Lists a folder of a remote host over SFTP.
	/// </summary>
	/// <remarks>
	/// The listing is bounded by <see cref="SshOptions.MaxListEntries"/> and <see cref="SshOptions.MaxListVisitedEntries"/> and says when
	/// it left entries out. A link is listed with size 0 and not entered. The order is that of the server.
	/// </remarks>
	/// <param name="request">Which folder, and how.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entries and whether there are more.</returns>
	/// <exception cref="StepFailureException">
	/// The connection fails, the path is not a folder, the request is not usable, or the server returns a name or path that is too long.
	/// </exception>
	[Step(Name = "Sftp/List", Version = "V1")]
	Task<SftpListResultV1> ListV1Async(SftpListRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Tests whether a path leads to something on a remote host, over SFTP.
	/// </summary>
	/// <param name="request">The path to look for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether something is there and, if so, what. Links are followed.</returns>
	/// <exception cref="StepFailureException">The connection fails, or the server refuses to say.</exception>
	[Step(Name = "Sftp/Exists", Version = "V1")]
	Task<SftpExistsResultV1> ExistsV1Async(SftpExistsRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Moves or renames a file on a remote host, over SFTP.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Takes a file, not a folder or a link. A run that finds the source gone and a file at the destination succeeds with
	/// <see cref="SftpMoveResultV1.AlreadyDone"/>, so the step may run again.
	/// </para>
	/// <para>
	/// Without <see cref="SftpMoveRequestV1.Overwrite"/> anything at the destination fails the step. With it, a file or a link there is
	/// renamed aside, the source takes its place and the old one is removed, so a failed move leaves the destination as it was; this is
	/// not one atomic step, and a run that is cut off in between leaves the old file beside the destination under a name that starts with
	/// <c>.replaced-</c>. A link is replaced itself, never what it leads to. A folder is never replaced.
	/// </para>
	/// <para>
	/// Links on the way to either path are followed. The rename itself follows none, so a source that turns into a link after it was
	/// checked moves as a link. SFTP has no way to hold a folder open while it is used: a folder above either path that is swapped for a
	/// link in the moment between the last check and the rename takes the rename with it.
	/// </para>
	/// </remarks>
	/// <param name="request">The source and the destination.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the destination and whether the move was already done.</returns>
	/// <exception cref="StepFailureException">
	/// A path is the root or holds <c>.</c> or <c>..</c>, neither file exists, the source is a link or a folder, the destination exists and
	/// may not be replaced, or the server refuses.
	/// </exception>
	[Step(Name = "Sftp/Move", Version = "V1")]
	Task<SftpMoveResultV1> MoveV1Async(SftpMoveRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes a file, a link or a folder on a remote host, over SFTP.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A link is removed itself, never what it leads to, also inside a folder that is deleted with its content. Links on the way to the
	/// path are followed, as by <c>rm</c>: <c>shortcut/report.csv</c> deletes the file in the folder that <c>shortcut</c> leads to.
	/// </para>
	/// <para>
	/// A recursive delete reads the whole tree first and deletes nothing when it holds more than
	/// <see cref="SshOptions.MaxDeleteEntries"/> entries. It is not atomic: after a failure or a cancellation part of the tree may be
	/// gone, and running the step again removes the rest.
	/// </para>
	/// <para>
	/// SFTP has no way to hold a folder open while it is used. Each folder is checked again right before an entry of it is removed, but a
	/// folder swapped for a link in the moment between that check and the removal takes the removal with it, to an entry of the same name.
	/// </para>
	/// </remarks>
	/// <param name="request">What to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether something was deleted.</returns>
	/// <exception cref="StepFailureException">
	/// The path is the root or holds <c>.</c> or <c>..</c>, the folder is not empty and the request is not recursive, the tree is over the
	/// limit, a folder changes while the step runs, the path is missing and that is not ignored, or the server refuses.
	/// </exception>
	[Step(Name = "Sftp/Delete", Version = "V1")]
	Task<SftpDeleteResultV1> DeleteV1Async(SftpDeleteRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a folder on a remote host, with the folders above it that are missing, over SFTP.
	/// </summary>
	/// <remarks>A folder that is there, also behind a link, is left as it is, so the step may run again.</remarks>
	/// <param name="request">The folder to create.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether a folder was created.</returns>
	/// <exception cref="StepFailureException">
	/// The path is the root or holds <c>.</c> or <c>..</c>, something that is no folder is in the way, or the server refuses.
	/// </exception>
	[Step(Name = "Sftp/CreateDirectory", Version = "V1")]
	Task<SftpCreateDirectoryResultV1> CreateDirectoryV1Async(SftpCreateDirectoryRequestV1 request, CancellationToken cancellationToken = default);
}
