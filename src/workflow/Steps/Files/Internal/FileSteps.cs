// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>The implementation of <see cref="IFileSteps"/>.</summary>
internal sealed class FileSteps : IFileSteps
{
	/// <inheritdoc/>
	public Task<FileReadResultV1> ReadV1Async(FileReadRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FileWriteResultV1> WriteV1Async(FileWriteRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FileTransferResultV1> CopyV1Async(FileTransferRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FileTransferResultV1> MoveV1Async(FileTransferRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FileDeleteResultV1> DeleteV1Async(FileDeleteRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FileListResultV1> ListV1Async(FileListRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FileHashResultV1> HashV1Async(FileHashRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FileArchiveResultV1> ArchiveV1Async(FileArchiveRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<FileExtractResultV1> ExtractV1Async(FileExtractRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
