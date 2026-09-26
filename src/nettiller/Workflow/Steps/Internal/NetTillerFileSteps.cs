// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Provides the file transfer step implementations for workflows, backed by <see cref="INetTillerClient"/>.
/// </summary>
/// <remarks>
/// <para>
/// A thin wrapper over <see cref="INetTillerClient.TransferFileAsync"/>. Transfers stream between the device and a path on
/// the worker's file system, confined by Core to <see cref="NetTillerOptions.FileTransferRoot"/>; the only content that
/// enters the workflow history is an inline upload, which is capped by
/// <see cref="NetTillerStepOptions.MaxInlineTransferBytes"/>. Downloads never return content.
/// </para>
/// <para>
/// The overall timeout of an upload or download is <see cref="NetTillerStepExecutor.FileStepTimeout"/>, not the plain
/// <see cref="NetTillerStepOptions.StepTimeout"/>: it is raised, when necessary, to cover the Core session-acquire,
/// connection, and <see cref="NetTillerOptions.FileTransferTimeout"/> allowances, so the short default step timeout does not cut a
/// long transfer off.
/// </para>
/// </remarks>
/// <seealso cref="INetTillerFileSteps"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated by the step registration factories and used as the implementation of INetTillerFileSteps, whose methods the Workflow engine invokes reflectively, so it is not actually unused.")]
internal sealed class NetTillerFileSteps : INetTillerFileSteps
{
	private readonly INetTillerClient _client;
	private readonly NetTillerStepExecutor _executor;

	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerFileSteps"/> class.
	/// </summary>
	/// <param name="client">The Core client.</param>
	/// <param name="executor">The shared executor.</param>
	public NetTillerFileSteps(INetTillerClient client, NetTillerStepExecutor executor)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(executor);

		_client = client;
		_executor = executor;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown with an <c>[NT:Code]</c> reason when <c>request.RemotePath</c> is blank, or not exactly one of <c>LocalPath</c> and <c>InlineContentBase64</c> is set (<c>Unsupported</c>), the inline content is malformed or over the configured cap, the target cannot be resolved, or the transfer fails.
	/// </exception>
	public async Task<DeviceFileTransferResultV2> UploadFileV2Async(DeviceFileUploadRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		NetTillerRequestValidation.RequireUpload(request, _executor.Options.MaxInlineTransferBytes);

		// Exactly one of the two is set: the validation above refused every other combination.
		bool hasLocalPath = !string.IsNullOrWhiteSpace(request.LocalPath);
		bool hasInline = request.InlineContentBase64 is not null;

		// A ReadOnlyMemory<byte>? must stay null for a path-based upload: converting a null byte[] (or a conditional that mixes
		// null with a ReadOnlyMemory<byte>) yields an empty, non-null value, which Core would treat as an empty inline upload.
		ReadOnlyMemory<byte>? content = null;
		if (hasInline)
		{
			content = new ReadOnlyMemory<byte>(DecodeInlineContent(request.InlineContentBase64!));
		}

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		FileTransferRequest transfer = new()
		{
			Direction = FileTransferDirection.Put,
			RemotePath = request.RemotePath,
			LocalPath = hasLocalPath ? request.LocalPath : null,
			Content = content,
			FileSystem = request.FileSystem,
			Overwrite = request.Overwrite,
			VerifyHash = request.VerifyHash,
		};

		return await RunTransferAsync(NetTillerOperations.FILE_UPLOAD, target, transfer, hasLocalPath ? request.LocalPath : null, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">Thrown with an <c>[NT:Code]</c> reason when <c>request.RemotePath</c> or <c>request.LocalPath</c> is blank (<c>Unsupported</c>), the target cannot be resolved, or the transfer fails.</exception>
	public async Task<DeviceFileTransferResultV2> DownloadFileV2Async(DeviceFileDownloadRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		NetTillerRequestValidation.RequireDownload(request);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		FileTransferRequest transfer = new()
		{
			Direction = FileTransferDirection.Get,
			RemotePath = request.RemotePath,
			LocalPath = request.LocalPath,
			FileSystem = request.FileSystem,
			Overwrite = request.Overwrite,
			VerifyHash = request.VerifyHash,
		};

		return await RunTransferAsync(NetTillerOperations.FILE_DOWNLOAD, target, transfer, request.LocalPath, cancellationToken).ConfigureAwait(false);
	}

	private static string? ClassifyFileFailure(Exception exception)
		=> exception is IOException or UnauthorizedAccessException ? DeviceErrorCodes.TRANSFER_FAILED : null;

	private Task<DeviceFileTransferResultV2> RunTransferAsync(string operation, DeviceTarget target, FileTransferRequest transfer, string? localPath, CancellationToken cancellationToken)
		=> _executor.RunAsync(
			operation,
			_executor.ResolveDeviceType(target),
			async token =>
			{
				FileTransferResult raw = await _client.TransferFileAsync(target, transfer, token).ConfigureAwait(false);
				return new DeviceFileTransferResultV2(
					transfer.RemotePath,
					localPath,
					raw.BytesTransferred,
					raw.Sha256,
					raw.Verified,
					raw.Skipped,
					raw.Duration);
			},
			cancellationToken,
			classify: ClassifyFileFailure,
			timeout: _executor.FileStepTimeout,
			target: target);

	// The size and the alphabet of the content were checked by the validation; the decoder is the last word on whether it is base64.
	private byte[] DecodeInlineContent(string base64)
	{
		try
		{
			return Convert.FromBase64String(base64);
		}
		catch (FormatException)
		{
			throw _executor.CreateFailure(DeviceErrorCodes.UNSUPPORTED, "The inline content is not valid base64.");
		}
	}
}
