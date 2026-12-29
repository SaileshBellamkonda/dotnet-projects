// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Workflow steps that work on the files of an FTPS server, through a named connection.</summary>
/// <remarks>
/// <para>
/// Every request names a connection of type <c>ftp</c>. Its settings are <c>Host</c>, <c>Port</c> (21, or 990 with implicit TLS),
/// <c>Auth:UserName</c>, <c>Auth:Password</c>, <c>Tls</c> (<c>Explicit</c>, the default, <c>Implicit</c>, or <c>None</c> where
/// <see cref="FtpStepOptions.AllowPlaintext"/> is set) and <c>CertificateThumbprint</c>. With a <c>CertificateThumbprint</c>, only the server
/// certificate of that SHA-256 thumbprint is accepted; without one, a certificate that the operating system trusts.
/// </para>
/// <para>
/// A step gives up when the server says nothing, or takes nothing, for 60 seconds. That is no limit on a transfer, which may take as long as it
/// moves. A step can take about twice that to return, because the reply that ends a transfer is waited for too.
/// </para>
/// <para>
/// A relative path is read from the folder the server puts the session in. A path with a control character is refused, and so is a new name that
/// begins or ends with a space: some servers, pure-ftpd among them, store an underscore instead.
/// </para>
/// <para>
/// FTP has no command that acts on an entry without following the links on the way to it. <c>List</c>, <c>Move</c> and <c>Delete</c> therefore
/// enter a folder, ask the server what that folder is called and act on entries by their name in it, so that a folder swapped for a link is
/// noticed. This holds where the server names the target of a link in its answer to <c>PWD</c> and stays in the folder it entered, as
/// pure-ftpd and vsftpd do. On a server that does neither, a link that it also lists as a folder is taken for the folder.
/// </para>
/// <para>
/// Folders are listed with <c>MLSD</c>, and with <c>LIST</c> on a server without it. There only the form of <c>ls -l</c> is read, no times are
/// known, and a single entry is found by reading its folder, up to <see cref="FtpStepOptions.MaxListVisitedEntries"/> entries. A listing is
/// read one line at a time, and given up past 8 KiB in a line or 64 MiB in all.
/// </para>
/// <para>
/// With a service key the step names are prefixed with it, for example <c>Partner/Ftp/Upload</c>.
/// </para>
/// </remarks>
public interface IFtpSteps
{
	/// <summary>Uploads a file of the worker, or inline content, to the server.</summary>
	/// <param name="request">The connection, the content and the destination.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the path, the size and, when asked for, the digest.</returns>
	/// <exception cref="StepFailureException">
	/// The local path is refused (before any connection), not exactly one content is given, the content passes a limit, the destination exists
	/// and may not be replaced, the connection cannot be used, the server refuses, or it then holds another number of bytes than were sent.
	/// </exception>
	/// <remarks>
	/// After the transfer the server is asked for the size of the file. A server that does not offer SIZE, or refuses it, is believed when it
	/// confirms the transfer. A file of the wrong size stays on the server: a retry overwrites it, and is refused where
	/// <see cref="FtpUploadRequestV1.Overwrite"/> is <see langword="false"/>. A link at the destination is not looked for: the server decides
	/// what becomes of it, and vsftpd writes to the file it leads to.
	/// </remarks>
	[Step(Name = "Ftp/Upload", Version = "V1", Label = "Upload a file over FTPS",
		Description = "Uploads a file of the worker, or small inline content, to an FTPS server.", ConnectionsMarked = true)]
	Task<FtpTransferResultV1> UploadV1Async(FtpUploadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Downloads a file of the server to the worker, or returns its content inline.</summary>
	/// <param name="request">The connection, the source and the destination.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the paths, the size and, when asked for, the digest or the content.</returns>
	/// <exception cref="StepFailureException">
	/// The local path is refused (before any connection), is a folder or a configured root, or has a file that may not be replaced, the file
	/// passes a limit, the connection cannot be used, or the server refuses.
	/// </exception>
	[Step(Name = "Ftp/Download", Version = "V1", Label = "Download a file over FTPS",
		Description = "Writes a file of an FTPS server to the worker, or returns small content inline.", ConnectionsMarked = true)]
	Task<FtpTransferResultV1> DownloadV1Async(FtpDownloadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Lists a folder of the server.</summary>
	/// <remarks>
	/// The listing is bounded by <see cref="FtpStepOptions.MaxListEntries"/> and <see cref="FtpStepOptions.MaxListVisitedEntries"/> and says when
	/// it left entries out. A link is listed with size 0 and not entered. The order is that of the server.
	/// </remarks>
	/// <param name="request">The connection, the folder and how to list it.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entries and whether there are more.</returns>
	/// <exception cref="StepFailureException">
	/// The connection cannot be used, the path is not a folder, the request is not usable, or the server refuses.
	/// </exception>
	[Step(Name = "Ftp/List", Version = "V1", Label = "List an FTPS folder",
		Description = "Returns the entries of a folder of an FTPS server, up to a bound.", ConnectionsMarked = true)]
	Task<FtpListResultV1> ListV1Async(FtpListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Tests whether a path leads to something on the server.</summary>
	/// <param name="request">The connection and the path.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether something is there and, if so, what. Links are followed.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or the server refuses to say.</exception>
	[Step(Name = "Ftp/Exists", Version = "V1", Label = "Test an FTPS path",
		Description = "Says whether a path of an FTPS server leads to a file or a folder.", ConnectionsMarked = true)]
	Task<FtpExistsResultV1> ExistsV1Async(FtpExistsRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Moves or renames a file on the server.</summary>
	/// <remarks>
	/// <para>
	/// Takes a file, not a folder or a link. A run that finds the source gone and a file at the destination succeeds with
	/// <see cref="FtpMoveResultV1.AlreadyDone"/>, so the step may run again.
	/// </para>
	/// <para>
	/// Without <see cref="FtpMoveRequestV1.Overwrite"/> anything at the destination fails the step. With it, a file or a link there is renamed
	/// aside under a name that begins with <c>.replaced-</c>, the source takes its place and the old one is removed, so a failed move leaves the
	/// destination as it was. A link is replaced itself, never what it leads to. A folder is never replaced.
	/// </para>
	/// <para>
	/// Links on the way to either path are followed. The rename follows none at the source. Where the destination is in another folder, the
	/// server resolves that folder once more when it renames: a link swapped in after the last check takes the file with it. Most servers also
	/// rename onto a file, so one that appears at the destination in that moment is replaced even without <c>Overwrite</c>.
	/// </para>
	/// </remarks>
	/// <param name="request">The connection, the source and the destination.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the destination and whether the move was already done.</returns>
	/// <exception cref="StepFailureException">
	/// A path is the root or holds <c>.</c> or <c>..</c>, neither file exists, the source is a link or a folder, the destination exists and may not
	/// be replaced, or the server refuses.
	/// </exception>
	[Step(Name = "Ftp/Move", Version = "V1", Label = "Move an FTPS file",
		Description = "Moves or renames a file on an FTPS server. Running it again succeeds.", ConnectionsMarked = true)]
	Task<FtpMoveResultV1> MoveV1Async(FtpMoveRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Deletes a file, a link or a folder on the server.</summary>
	/// <remarks>
	/// <para>
	/// A link is removed itself, never what it leads to, also inside a folder that is deleted with its content. Links on the way to the path are
	/// followed. Before each removal the server is asked again which folder the session is in, and the entry is removed by its name in it.
	/// </para>
	/// <para>
	/// A recursive delete reads the whole tree first and deletes nothing when it holds more than <see cref="FtpStepOptions.MaxDeleteEntries"/>
	/// entries. It is not atomic: after a failure part of the tree may be gone, and running the step again removes the rest.
	/// </para>
	/// </remarks>
	/// <param name="request">The connection and what to delete.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether something was deleted.</returns>
	/// <exception cref="StepFailureException">
	/// The path is the root or holds <c>.</c> or <c>..</c>, the folder is not empty and the request is not recursive, the tree is over the limit, the
	/// path is missing and that is not ignored, or the server refuses.
	/// </exception>
	[Step(Name = "Ftp/Delete", Version = "V1", Label = "Delete on an FTPS server",
		Description = "Deletes a file or a folder on an FTPS server. A folder with content needs Recursive.", ConnectionsMarked = true)]
	Task<FtpDeleteResultV1> DeleteV1Async(FtpDeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Creates a folder on the server, with the folders above it that are missing.</summary>
	/// <remarks>A folder that is there, also behind a link, is left as it is, so the step may run again.</remarks>
	/// <param name="request">The connection and the folder.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether a folder was created.</returns>
	/// <exception cref="StepFailureException">
	/// The path is the root or holds <c>.</c> or <c>..</c>, something that is no folder is in the way, or the server refuses.
	/// </exception>
	[Step(Name = "Ftp/CreateDirectory", Version = "V1", Label = "Create an FTPS folder",
		Description = "Creates a folder on an FTPS server, with the folders above it.", ConnectionsMarked = true)]
	Task<FtpCreateDirectoryResultV1> CreateDirectoryV1Async(
		FtpCreateDirectoryRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
