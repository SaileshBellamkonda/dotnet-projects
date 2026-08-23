// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Provides SFTP file transfer activity implementations for DTFx orchestrations, backed by SSH.NET.
/// </summary>
/// <remarks>
/// <para>
/// The primary transfer path streams directly between the remote host and a path on the worker's filesystem, so the
/// DTFx orchestration history records only a byte count and the paths involved, never file content. An inline,
/// hard-capped base64 path is available for small payloads; see <see cref="SftpUploadRequestV1"/> and
/// <see cref="SftpDownloadRequestV1"/> for the exact contract and <see cref="SshOptions.MaxInlineTransferBytes"/> for
/// the cap.
/// </para>
/// <para>
/// Connection resolution, host key verification, and credential handling are identical to <see cref="SshActivities"/>.
/// </para>
/// </remarks>
/// <seealso cref="ISftpActivities"/>
/// <seealso cref="SshOptions"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the DTFx runtime and used as the implementation of ISftpActivities, so it is not actually unused.")]
internal sealed class SftpActivities : ISftpActivities
{
	private const int STREAM_BUFFER_SIZE = 81_920;

	#region Meters
	private readonly Meter _meterV1;
	#endregion

	#region Meter V1 Counters
	private readonly Counter<long> _uploadCountV1;
	private readonly Counter<long> _uploadFailureCountV1;
	private readonly UpDownCounter<long> _activeUploadV1;
	private readonly Histogram<double> _uploadDurationV1;
	private readonly Histogram<long> _uploadBytesV1;

	private readonly Counter<long> _downloadCountV1;
	private readonly Counter<long> _downloadFailureCountV1;
	private readonly UpDownCounter<long> _activeDownloadV1;
	private readonly Histogram<double> _downloadDurationV1;
	private readonly Histogram<long> _downloadBytesV1;
	#endregion

	private readonly SshOptions _sshOptions;
	private readonly ILogger<SftpActivities>? _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SftpActivities"/> class with required dependencies and telemetry instrumentation.
	/// </summary>
	/// <param name="sshOptions">The SSH configuration options containing connection target, credentials, and behavior settings.</param>
	/// <param name="logger">The optional logger instance for recording operation details and errors.</param>
	/// <param name="meterFactory">The optional meter factory for creating custom telemetry metrics. If <see langword="null"/>, uses <see cref="DTFxMeter.Instance"/>.</param>
	public SftpActivities(
		SshOptions sshOptions,
		ILogger<SftpActivities>? logger,
		IMeterFactory? meterFactory)
	{
		_sshOptions = sshOptions;
		_logger = logger;

		_meterV1 = meterFactory?.Create(DTFxMeter.METER_NAME, "V1", [new("ssh.host", sshOptions.Host ?? "(request)")])
			?? DTFxMeter.Instance;

		_uploadCountV1 = _meterV1.CreateCounter<long>("activity.sftp.upload.runs");
		_uploadFailureCountV1 = _meterV1.CreateCounter<long>("activity.sftp.upload.failures");
		_activeUploadV1 = _meterV1.CreateUpDownCounter<long>("activity.sftp.upload.active");
		_uploadDurationV1 = _meterV1.CreateHistogram<double>("activity.sftp.upload.duration", "ms");
		_uploadBytesV1 = _meterV1.CreateHistogram<long>("activity.sftp.upload.bytes", "By");

		_downloadCountV1 = _meterV1.CreateCounter<long>("activity.sftp.download.runs");
		_downloadFailureCountV1 = _meterV1.CreateCounter<long>("activity.sftp.download.failures");
		_activeDownloadV1 = _meterV1.CreateUpDownCounter<long>("activity.sftp.download.active");
		_downloadDurationV1 = _meterV1.CreateHistogram<double>("activity.sftp.download.duration", "ms");
		_downloadBytesV1 = _meterV1.CreateHistogram<long>("activity.sftp.download.bytes", "By");
	}

	/// <summary>
	/// Resolves a connection, connects an <see cref="SftpClient"/>, runs <paramref name="operation"/>, and records telemetry.
	/// </summary>
	/// <param name="connection">The per-request connection override, if any.</param>
	/// <param name="operation">The transfer operation to run against the connected client.</param>
	/// <param name="runCounter">The counter incremented once per invocation.</param>
	/// <param name="failureCounter">The counter incremented once per failed invocation.</param>
	/// <param name="activeCounter">The up-down counter tracking concurrently active invocations.</param>
	/// <param name="durationHistogram">The histogram recording invocation duration in milliseconds.</param>
	/// <param name="bytesHistogram">The histogram recording bytes transferred.</param>
	/// <returns>The result of <paramref name="operation"/>.</returns>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when connection resolution fails, when the connection or transfer fails, or when <paramref name="operation"/> itself raises one.
	/// </exception>
	private Task<SftpTransferResultV1> ExecuteAsync(
		SshConnectionOverrideV1? connection,
		Func<SftpClient, Task<SftpTransferResultV1>> operation,
		Counter<long> runCounter,
		Counter<long> failureCounter,
		UpDownCounter<long> activeCounter,
		Histogram<double> durationHistogram,
		Histogram<long> bytesHistogram)
		=> SshOperationRunner.RunAsync(
			_sshOptions,
			connection,
			_logger,
			// No cancellation token reaches an activity method of this contract, so every SFTP call is bounded only by SftpOperationTimeout
			connectionInfo => new SftpClient(connectionInfo) { OperationTimeout = _sshOptions.SftpOperationTimeout },
			async (client, _) =>
			{
				SftpTransferResultV1 result = await operation(client).ConfigureAwait(false);
				bytesHistogram.Record(result.ByteCount);
				return result;
			},
			runCounter,
			failureCounter,
			activeCounter,
			durationHistogram);

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <c>request.RemotePath</c> is <see langword="null"/> or whitespace, or when exactly one of
	/// <c>request.LocalPath</c> / <c>request.InlineContentBase64</c> is not set.
	/// </exception>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when <c>request.LocalPath</c> is set but is not allowed by <see cref="SshOptions.AllowedLocalRoots"/>,
	/// when the connection cannot be established, the transfer fails, or the inline content exceeds
	/// <see cref="SshOptions.MaxInlineTransferBytes"/>.
	/// </exception>
	public Task<SftpTransferResultV1> UploadV1Async(SftpUploadRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.RemotePath);

		bool hasLocalPath = !string.IsNullOrWhiteSpace(request.LocalPath);
		bool hasInlineContent = request.InlineContentBase64 is not null;
		if (hasLocalPath == hasInlineContent)
		{
			throw new ArgumentException(
				"Exactly one of SftpUploadRequestV1.LocalPath or SftpUploadRequestV1.InlineContentBase64 must be set.",
				nameof(request));
		}

		// Resolved before ExecuteAsync opens any connection, so a disallowed LocalPath fails without ever
		// reaching the remote host.
		if (hasLocalPath)
		{
			request = request with { LocalPath = SftpLocalPathPolicy.ResolveAllowedLocalPath(request.LocalPath!, _sshOptions.AllowedLocalRoots) };
		}

		return ExecuteAsync(
			request.Connection,
			client => hasLocalPath ? UploadFromLocalPathAsync(client, request) : UploadFromInlineContentAsync(client, request),
			_uploadCountV1, _uploadFailureCountV1, _activeUploadV1, _uploadDurationV1, _uploadBytesV1);
	}

	private static async Task<SftpTransferResultV1> UploadFromLocalPathAsync(SftpClient client, SftpUploadRequestV1 request)
	{
		long startTimestamp = Stopwatch.GetTimestamp();

		if (request.CreateRemoteDirectory)
		{
			await EnsureRemoteDirectoryAsync(client, request.RemotePath).ConfigureAwait(false);
		}

		FileStream source = new(request.LocalPath!, FileMode.Open, FileAccess.Read, FileShare.Read, STREAM_BUFFER_SIZE, useAsync: true);
		await using (source.ConfigureAwait(false))
		{
			long byteCount = source.Length;
			await client.UploadFileAsync(source, request.RemotePath, request.Overwrite, null, CancellationToken.None).ConfigureAwait(false);

			string? sha256 = null;
			if (request.ComputeSha256)
			{
				source.Position = 0;
				byte[] hash = await SHA256.HashDataAsync(source, CancellationToken.None).ConfigureAwait(false);
				sha256 = Convert.ToHexString(hash);
			}

			return new SftpTransferResultV1(
				request.RemotePath,
				request.LocalPath,
				byteCount,
				sha256,
				Duration: Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()));
		}
	}

	private async Task<SftpTransferResultV1> UploadFromInlineContentAsync(SftpClient client, SftpUploadRequestV1 request)
	{
		long startTimestamp = Stopwatch.GetTimestamp();
		long maxInlineTransferBytes = _sshOptions.MaxInlineTransferBytes;
		string base64 = request.InlineContentBase64!;

		// Cheap pre-check on the encoded length before decoding, so an oversized history value never allocates.
		long estimatedBytes = (long)base64.Length / 4 * 3;
		if (estimatedBytes > maxInlineTransferBytes)
		{
			throw new DurableTaskFailureException(
				$"Inline upload content is approximately {estimatedBytes} bytes, which exceeds SshOptions.MaxInlineTransferBytes ({maxInlineTransferBytes}). Use LocalPath instead.");
		}

		byte[] content;
		try
		{
			content = Convert.FromBase64String(base64);
		}
		catch (FormatException ex)
		{
			throw new DurableTaskFailureException("SftpUploadRequestV1.InlineContentBase64 is not valid base64.", ex);
		}

		if (content.LongLength > maxInlineTransferBytes)
		{
			throw new DurableTaskFailureException(
				$"Inline upload content is {content.LongLength} bytes, which exceeds SshOptions.MaxInlineTransferBytes ({maxInlineTransferBytes}). Use LocalPath instead.");
		}

		if (request.CreateRemoteDirectory)
		{
			await EnsureRemoteDirectoryAsync(client, request.RemotePath).ConfigureAwait(false);
		}

		using MemoryStream source = new(content, writable: false);
		await client.UploadFileAsync(source, request.RemotePath, request.Overwrite, null, CancellationToken.None).ConfigureAwait(false);

		string? sha256 = request.ComputeSha256 ? Convert.ToHexString(SHA256.HashData(content)) : null;

		return new SftpTransferResultV1(
			request.RemotePath,
			LocalPath: null,
			content.LongLength,
			sha256,
			Duration: Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()));
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <c>request.RemotePath</c> is <see langword="null"/> or whitespace, or when exactly one of
	/// <c>request.LocalPath</c> / <c>request.ReturnInlineContent</c> is not set.
	/// </exception>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when <c>request.LocalPath</c> is set but is not allowed by <see cref="SshOptions.AllowedLocalRoots"/>,
	/// when the connection cannot be established, the transfer fails, or the remote file exceeds
	/// <see cref="SshOptions.MaxInlineTransferBytes"/> while <c>request.ReturnInlineContent</c> is set.
	/// </exception>
	public Task<SftpTransferResultV1> DownloadV1Async(SftpDownloadRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.RemotePath);

		bool hasLocalPath = !string.IsNullOrWhiteSpace(request.LocalPath);
		if (hasLocalPath == request.ReturnInlineContent)
		{
			throw new ArgumentException(
				"Exactly one of SftpDownloadRequestV1.LocalPath or SftpDownloadRequestV1.ReturnInlineContent must be set.",
				nameof(request));
		}

		// Resolved before ExecuteAsync opens any connection, so a disallowed LocalPath fails without ever
		// reaching the remote host.
		if (hasLocalPath)
		{
			request = request with { LocalPath = SftpLocalPathPolicy.ResolveAllowedLocalPath(request.LocalPath!, _sshOptions.AllowedLocalRoots) };
		}

		return ExecuteAsync(
			request.Connection,
			client => hasLocalPath ? DownloadToLocalPathAsync(client, request) : DownloadInlineAsync(client, request),
			_downloadCountV1, _downloadFailureCountV1, _activeDownloadV1, _downloadDurationV1, _downloadBytesV1);
	}

	private static async Task<SftpTransferResultV1> DownloadToLocalPathAsync(SftpClient client, SftpDownloadRequestV1 request)
	{
		long startTimestamp = Stopwatch.GetTimestamp();
		// Written to a temporary file next to the target and moved over it only on success, so a failed transfer
		// never destroys an existing file.
		long byteCount = await SftpLocalFileWriter.WriteAsync(
			request.LocalPath!,
			request.Overwrite,
			target => client.DownloadFileAsync(request.RemotePath, target, CancellationToken.None)).ConfigureAwait(false);

		string? sha256 = null;
		if (request.ComputeSha256)
		{
			FileStream verify = new(request.LocalPath!, FileMode.Open, FileAccess.Read, FileShare.Read, STREAM_BUFFER_SIZE, useAsync: true);
			await using (verify.ConfigureAwait(false))
			{
				byte[] hash = await SHA256.HashDataAsync(verify, CancellationToken.None).ConfigureAwait(false);
				sha256 = Convert.ToHexString(hash);
			}
		}

		return new SftpTransferResultV1(
			request.RemotePath,
			request.LocalPath,
			byteCount,
			sha256,
			Duration: Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()));
	}

	private async Task<SftpTransferResultV1> DownloadInlineAsync(SftpClient client, SftpDownloadRequestV1 request)
	{
		long startTimestamp = Stopwatch.GetTimestamp();

		// The remote file size is checked before any bytes are buffered, so an oversized file fails cheaply.
		SftpFileAttributes attributes = await client.GetAttributesAsync(request.RemotePath, CancellationToken.None).ConfigureAwait(false);
		if (attributes.Size > _sshOptions.MaxInlineTransferBytes)
		{
			throw new DurableTaskFailureException(
				$"Remote file '{request.RemotePath}' is {attributes.Size} bytes, which exceeds SshOptions.MaxInlineTransferBytes ({_sshOptions.MaxInlineTransferBytes}). Use LocalPath instead.");
		}

		using MemoryStream buffer = new();
		await client.DownloadFileAsync(request.RemotePath, buffer, CancellationToken.None).ConfigureAwait(false);
		byte[] content = buffer.ToArray();

		string? sha256 = request.ComputeSha256 ? Convert.ToHexString(SHA256.HashData(content)) : null;

		return new SftpTransferResultV1(
			request.RemotePath,
			LocalPath: null,
			content.LongLength,
			sha256,
			ContentBase64: Convert.ToBase64String(content),
			Duration: Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()));
	}

	/// <summary>
	/// Ensures every parent directory of <paramref name="remotePath"/> exists, creating any that are missing.
	/// </summary>
	/// <param name="client">The connected SFTP client.</param>
	/// <param name="remotePath">The remote file path whose parent directories must exist.</param>
	/// <remarks>
	/// Path separators are normalized to <c>/</c> before walking segments, since orchestrations in this solution run
	/// on Windows workers and a caller may supply a Windows-style path by habit.
	/// </remarks>
	private static async Task EnsureRemoteDirectoryAsync(SftpClient client, string remotePath)
	{
		string normalized = remotePath.Replace('\\', '/');
		int lastSlash = normalized.LastIndexOf('/');
		if (lastSlash <= 0)
		{
			return;
		}

		string directory = normalized[..lastSlash];
		if (string.IsNullOrEmpty(directory) || await client.ExistsAsync(directory, CancellationToken.None).ConfigureAwait(false))
		{
			return;
		}

		string[] segments = directory.Split('/', StringSplitOptions.RemoveEmptyEntries);
		StringBuilder currentPath = new(directory.StartsWith('/') ? "/" : string.Empty);
		foreach (string segment in segments)
		{
			if (currentPath.Length > 0 && currentPath[^1] != '/')
			{
				currentPath.Append('/');
			}

			currentPath.Append(segment);
			string path = currentPath.ToString();
			if (!await client.ExistsAsync(path, CancellationToken.None).ConfigureAwait(false))
			{
				await client.CreateDirectoryAsync(path, CancellationToken.None).ConfigureAwait(false);
			}
		}
	}
}
