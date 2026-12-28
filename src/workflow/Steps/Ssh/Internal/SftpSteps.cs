// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>
/// Provides SFTP file transfer, listing and existence test step implementations for workflows, backed by SSH.NET.
/// </summary>
/// <remarks>
/// <para>
/// The primary transfer path streams directly between the remote host and a path on the worker's filesystem, so the
/// workflow history records only a byte count and the paths involved, never file content. An inline, hard-capped
/// base64 path is available for small payloads; see <see cref="SftpUploadRequestV1"/> and
/// <see cref="SftpDownloadRequestV1"/> for the exact contract and <see cref="SshOptions.MaxInlineTransferBytes"/> for
/// the cap.
/// </para>
/// <para>
/// Connection resolution, host key verification, and credential handling are identical to <see cref="SshSteps"/>.
/// </para>
/// </remarks>
/// <seealso cref="ISftpSteps"/>
/// <seealso cref="SshOptions"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the Workflow runtime and used as the implementation of ISftpSteps, so it is not actually unused.")]
internal sealed partial class SftpSteps : ISftpSteps
{
	private const int STREAM_BUFFER_SIZE = 81_920;

	// A failure is kept in the workflow history, and its text can come from the server
	private const int MAX_FAILURE_LENGTH = 2_048;

	private const UnixFileMode PERMISSION_BITS =
		UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
		| UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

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

	private readonly Counter<long> _listCountV1;
	private readonly Counter<long> _listFailureCountV1;
	private readonly UpDownCounter<long> _activeListV1;
	private readonly Histogram<double> _listDurationV1;

	private readonly Counter<long> _existsCountV1;
	private readonly Counter<long> _existsFailureCountV1;
	private readonly UpDownCounter<long> _activeExistsV1;
	private readonly Histogram<double> _existsDurationV1;
	#endregion

	private readonly SshOptions _sshOptions;
	private readonly ILogger<SftpSteps>? _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SftpSteps"/> class with required dependencies and telemetry instrumentation.
	/// </summary>
	/// <param name="sshOptions">The SSH configuration options containing connection target, credentials, and behavior settings.</param>
	/// <param name="logger">The optional logger instance for recording operation details and errors.</param>
	/// <param name="meterFactory">The optional meter factory for creating custom telemetry metrics. If <see langword="null"/>, uses <see cref="WorkflowInfrastructureMeter.Instance"/>.</param>
	public SftpSteps(
		SshOptions sshOptions,
		ILogger<SftpSteps>? logger,
		IMeterFactory? meterFactory)
	{
		_sshOptions = sshOptions;
		_logger = logger;

		_meterV1 = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

		_uploadCountV1 = _meterV1.CreateCounter<long>("step.sftp.upload.runs");
		_uploadFailureCountV1 = _meterV1.CreateCounter<long>("step.sftp.upload.failures");
		_activeUploadV1 = _meterV1.CreateUpDownCounter<long>("step.sftp.upload.active");
		_uploadDurationV1 = _meterV1.CreateHistogram<double>("step.sftp.upload.duration", "ms");
		_uploadBytesV1 = _meterV1.CreateHistogram<long>("step.sftp.upload.bytes", "By");

		_downloadCountV1 = _meterV1.CreateCounter<long>("step.sftp.download.runs");
		_downloadFailureCountV1 = _meterV1.CreateCounter<long>("step.sftp.download.failures");
		_activeDownloadV1 = _meterV1.CreateUpDownCounter<long>("step.sftp.download.active");
		_downloadDurationV1 = _meterV1.CreateHistogram<double>("step.sftp.download.duration", "ms");
		_downloadBytesV1 = _meterV1.CreateHistogram<long>("step.sftp.download.bytes", "By");

		_listCountV1 = _meterV1.CreateCounter<long>("step.sftp.list.runs");
		_listFailureCountV1 = _meterV1.CreateCounter<long>("step.sftp.list.failures");
		_activeListV1 = _meterV1.CreateUpDownCounter<long>("step.sftp.list.active");
		_listDurationV1 = _meterV1.CreateHistogram<double>("step.sftp.list.duration", "ms");

		_existsCountV1 = _meterV1.CreateCounter<long>("step.sftp.exists.runs");
		_existsFailureCountV1 = _meterV1.CreateCounter<long>("step.sftp.exists.failures");
		_activeExistsV1 = _meterV1.CreateUpDownCounter<long>("step.sftp.exists.active");
		_existsDurationV1 = _meterV1.CreateHistogram<double>("step.sftp.exists.duration", "ms");
	}

	/// <summary>
	/// Resolves a connection, runs <paramref name="operation"/> with it, and records telemetry.
	/// </summary>
	/// <param name="connection">The per-request connection override, if any.</param>
	/// <param name="operation">Connects with the resolved connection and does the work of the step.</param>
	/// <param name="runCounter">The counter incremented once per invocation.</param>
	/// <param name="failureCounter">The counter incremented once per failed invocation.</param>
	/// <param name="activeCounter">The up-down counter tracking concurrently active invocations.</param>
	/// <param name="durationHistogram">The histogram recording invocation duration in milliseconds.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>The result of <paramref name="operation"/>.</returns>
	/// <exception cref="StepFailureException">
	/// Thrown when connection resolution fails, when the connection or the operation fails, or when <paramref name="operation"/> itself raises one.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "General exception handling is required so every SSH.NET and filesystem failure mode is converted to a StepFailureException for workflow error handling.")]
	private async Task<TResult> ExecuteAsync<TResult>(
		SshConnectionOverrideV1? connection,
		Func<SshConnectionContext, Task<TResult>> operation,
		Counter<long> runCounter,
		Counter<long> failureCounter,
		UpDownCounter<long> activeCounter,
		Histogram<double> durationHistogram,
		CancellationToken cancellationToken)
	{
		activeCounter.Add(1);
		runCounter.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();

		SshConnectionContext? context = null;
		try
		{
			context = SshConnectionFactory.Create(_sshOptions, connection, _logger);
			return await operation(context).ConfigureAwait(false);
		}
		catch (SshConnectionException ex) when (context?.HostKeyRejectionReason is not null)
		{
			failureCounter.Add(1);
			_logger?.LogException(context.HostKeyRejectionReason, ex);
			throw new StepFailureException(context.HostKeyRejectionReason, ex);
		}
		catch (StepFailureException)
		{
			failureCounter.Add(1);
			throw;
		}
		// A cancellation requested through the step's own token is the dispatcher's signal (a lost lease, a pump abort or an
		// attempt timeout) and must reach it as a cancellation, not as a step failure.
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			failureCounter.Add(1);
			throw Failure(ex);
		}
		finally
		{
			context?.Dispose();
			activeCounter.Add(-1);
			durationHistogram.Record(Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()).TotalMilliseconds);
		}
	}

	// A server knows the password it was sent and writes its own error text, so that text is checked before it is kept or logged
	private StepFailureException Failure(Exception error)
	{
		string message = error.Message;
		string details = error.ToString();
		bool holdsSecret = false;
		foreach (string? secret in (string?[])[_sshOptions.Password, _sshOptions.PrivateKeyPassphrase, _sshOptions.PrivateKey])
		{
			if (!string.IsNullOrEmpty(secret) && details.Contains(secret, StringComparison.Ordinal))
			{
				holdsSecret = true;
				message = message.Replace(secret, "***", StringComparison.Ordinal);
			}
		}

		if (!holdsSecret && message.Length <= MAX_FAILURE_LENGTH)
		{
			_logger?.LogException(message, error);
			return new StepFailureException(message, error);
		}

		// The exception itself would carry the text on, so it is left behind
		message = message.Length > MAX_FAILURE_LENGTH ? message[..MAX_FAILURE_LENGTH] : message;
		if (_logger is not null)
		{
			LogSftpFailure(_logger, message);
		}

		return new StepFailureException(message, failureDetails: null);
	}

	[LoggerMessage(LogLevel.Error, "SFTP step failed: {reason}")]
	private static partial void LogSftpFailure(ILogger logger, string reason);

	private SftpClient CreateClient(SshConnectionContext context)
	{
		SftpClient client = new(context.ConnectionInfo)
		{
			OperationTimeout = _sshOptions.SftpOperationTimeout,
		};
		client.KeepAliveInterval = _sshOptions.KeepAliveInterval;
		client.HostKeyReceived += context.OnHostKeyReceived;
		return client;
	}

	private async Task<SftpTransferResultV1> TransferAsync(
		SshConnectionContext context,
		Func<SftpClient, Task<SftpTransferResultV1>> transfer,
		Histogram<long> bytesHistogram,
		CancellationToken cancellationToken)
	{
		using SftpClient client = CreateClient(context);
		await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
		SftpTransferResultV1 result = await transfer(client).ConfigureAwait(false);
		bytesHistogram.Record(result.ByteCount);
		return result;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <c>request.RemotePath</c> is <see langword="null"/> or whitespace, or when exactly one of
	/// <c>request.LocalPath</c> / <c>request.InlineContentBase64</c> is not set.
	/// </exception>
	/// <exception cref="StepFailureException">
	/// Thrown when <c>request.LocalPath</c> is set but is not allowed by <see cref="SshOptions.AllowedLocalRoots"/>,
	/// when the connection cannot be established, the transfer fails, or the inline content exceeds
	/// <see cref="SshOptions.MaxInlineTransferBytes"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public Task<SftpTransferResultV1> UploadV1Async(SftpUploadRequestV1 request, CancellationToken cancellationToken = default)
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
			request = request with { LocalPath = ResolveLocalPath(request.LocalPath!, _sshOptions.AllowedLocalRoots, ConfinedPathIntent.Read) };
		}

		return ExecuteAsync(
			request.Connection,
			context => TransferAsync(
				context,
				client => hasLocalPath ? UploadFromLocalPathAsync(client, request, cancellationToken) : UploadFromInlineContentAsync(client, request, cancellationToken),
				_uploadBytesV1,
				cancellationToken),
			_uploadCountV1, _uploadFailureCountV1, _activeUploadV1, _uploadDurationV1, cancellationToken);
	}

	private static async Task<SftpTransferResultV1> UploadFromLocalPathAsync(SftpClient client, SftpUploadRequestV1 request, CancellationToken cancellationToken)
	{
		long startTimestamp = Stopwatch.GetTimestamp();

		if (request.CreateRemoteDirectory)
		{
			await EnsureRemoteDirectoryAsync(client, request.RemotePath, cancellationToken).ConfigureAwait(false);
		}

		FileStream source = new(request.LocalPath!, FileMode.Open, FileAccess.Read, FileShare.Read, STREAM_BUFFER_SIZE, useAsync: true);
		await using (source.ConfigureAwait(false))
		{
			long byteCount = source.Length;
			await client.UploadFileAsync(source, request.RemotePath, request.Overwrite, null, cancellationToken).ConfigureAwait(false);

			string? sha256 = null;
			if (request.ComputeSha256)
			{
				source.Position = 0;
				byte[] hash = await SHA256.HashDataAsync(source, cancellationToken).ConfigureAwait(false);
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

	private async Task<SftpTransferResultV1> UploadFromInlineContentAsync(SftpClient client, SftpUploadRequestV1 request, CancellationToken cancellationToken)
	{
		long startTimestamp = Stopwatch.GetTimestamp();
		long maxInlineTransferBytes = _sshOptions.MaxInlineTransferBytes;
		string base64 = request.InlineContentBase64!;

		// Cheap pre-check on the encoded length before decoding, so an oversized history value never allocates.
		long estimatedBytes = (long)base64.Length / 4 * 3;
		if (estimatedBytes > maxInlineTransferBytes)
		{
			throw new StepFailureException(
				$"Inline upload content is approximately {estimatedBytes} bytes, which exceeds SshOptions.MaxInlineTransferBytes ({maxInlineTransferBytes}). Use LocalPath instead.",
				failureDetails: null);
		}

		byte[] content;
		try
		{
			content = Convert.FromBase64String(base64);
		}
		catch (FormatException ex)
		{
			throw new StepFailureException("SftpUploadRequestV1.InlineContentBase64 is not valid base64.", ex);
		}

		if (content.LongLength > maxInlineTransferBytes)
		{
			throw new StepFailureException(
				$"Inline upload content is {content.LongLength} bytes, which exceeds SshOptions.MaxInlineTransferBytes ({maxInlineTransferBytes}). Use LocalPath instead.",
				failureDetails: null);
		}

		if (request.CreateRemoteDirectory)
		{
			await EnsureRemoteDirectoryAsync(client, request.RemotePath, cancellationToken).ConfigureAwait(false);
		}

		using MemoryStream source = new(content, writable: false);
		await client.UploadFileAsync(source, request.RemotePath, request.Overwrite, null, cancellationToken).ConfigureAwait(false);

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
	/// <exception cref="StepFailureException">
	/// Thrown when <c>request.LocalPath</c> is set but is not allowed by <see cref="SshOptions.AllowedLocalRoots"/>,
	/// when the connection cannot be established, the transfer fails, or the remote file exceeds
	/// <see cref="SshOptions.MaxInlineTransferBytes"/> while <c>request.ReturnInlineContent</c> is set.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public Task<SftpTransferResultV1> DownloadV1Async(SftpDownloadRequestV1 request, CancellationToken cancellationToken = default)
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
			request = request with { LocalPath = ResolveLocalPath(request.LocalPath!, _sshOptions.AllowedLocalRoots, ConfinedPathIntent.Write) };
		}

		return ExecuteAsync(
			request.Connection,
			context => TransferAsync(
				context,
				client => hasLocalPath ? DownloadToLocalPathAsync(client, request, cancellationToken) : DownloadInlineAsync(client, request, cancellationToken),
				_downloadBytesV1,
				cancellationToken),
			_downloadCountV1, _downloadFailureCountV1, _activeDownloadV1, _downloadDurationV1, cancellationToken);
	}

	private async Task<SftpTransferResultV1> DownloadToLocalPathAsync(SftpClient client, SftpDownloadRequestV1 request, CancellationToken cancellationToken)
	{
		long startTimestamp = Stopwatch.GetTimestamp();
		long byteCount = await WriteDownloadAsync(
			request.LocalPath!,
			_sshOptions.AllowedLocalRoots,
			request.Overwrite,
			(target, token) => client.DownloadFileAsync(request.RemotePath, target, token),
			cancellationToken).ConfigureAwait(false);

		string? sha256 = null;
		if (request.ComputeSha256)
		{
			FileStream verify = new(request.LocalPath!, FileMode.Open, FileAccess.Read, FileShare.Read, STREAM_BUFFER_SIZE, useAsync: true);
			await using (verify.ConfigureAwait(false))
			{
				byte[] hash = await SHA256.HashDataAsync(verify, cancellationToken).ConfigureAwait(false);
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

	private async Task<SftpTransferResultV1> DownloadInlineAsync(SftpClient client, SftpDownloadRequestV1 request, CancellationToken cancellationToken)
	{
		long startTimestamp = Stopwatch.GetTimestamp();

		// The remote file size is checked before any bytes are buffered, so an oversized file fails cheaply.
		SftpFileAttributes attributes = await client.GetAttributesAsync(request.RemotePath, cancellationToken).ConfigureAwait(false);
		if (attributes.Size > _sshOptions.MaxInlineTransferBytes)
		{
			throw InlineDownloadTooLarge(request.RemotePath, $"is {attributes.Size} bytes, which exceeds");
		}

		// That size can be stale by the time the file is read (a file still being written), so the target enforces the limit too.
		using MemoryStream buffer = new();
		using CappedStream target = new(buffer, _sshOptions.MaxInlineTransferBytes, leaveOpen: true);
		try
		{
			await client.DownloadFileAsync(request.RemotePath, target, cancellationToken).ConfigureAwait(false);
		}
		catch (IOException) when (target.LimitExceeded)
		{
			throw InlineDownloadTooLarge(request.RemotePath, "exceeds");
		}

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

	/// <summary>Writes a download to its local file.</summary>
	/// <param name="destination">The path that <see cref="ResolveLocalPath"/> returned for the request.</param>
	/// <param name="allowedRoots"><see cref="SshOptions.AllowedLocalRoots"/>.</param>
	/// <param name="overwrite">Whether an existing file may be replaced.</param>
	/// <param name="download">Writes the content of the remote file to the stream it is given.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of bytes written.</returns>
	/// <remarks>A replaced file keeps its permission bits.</remarks>
	/// <exception cref="StepFailureException">Thrown when the path is no longer the one that was checked before connecting.</exception>
	internal static Task<long> WriteDownloadAsync(
		string destination, IList<string> allowedRoots, bool overwrite, Func<Stream, CancellationToken, Task> download, CancellationToken cancellationToken)
		// Written to a temporary file next to the target and moved over it only on success, so a failed transfer
		// never destroys an existing file.
		=> AtomicFileWriter.WriteAsync(
			destination,
			overwrite,
			newFile => ReplacedMode(destination, newFile),
			(target, token) =>
			{
				// Resolved again once the temporary file exists, so that a folder that became a link since the first check gets no content
				return string.Equals(ResolveLocalPath(destination, allowedRoots, ConfinedPathIntent.Write), destination, StringComparison.Ordinal)
					? download(target, token)
					: throw new StepFailureException($"LocalPath '{destination}' is not allowed: it changed while the step ran.", failureDetails: null);
			},
			cancellationToken);

	// A replaced file keeps its permissions, so that the download is no wider than what was there
	private static UnixFileMode ReplacedMode(string destination, UnixFileMode newFile)
		=> !OperatingSystem.IsWindows() && File.Exists(destination) ? File.GetUnixFileMode(destination) & PERMISSION_BITS : newFile;

	/// <summary>Confines a <c>LocalPath</c> to the allowed roots, before any connection is opened.</summary>
	/// <param name="localPath">The path of the request, which can come from a workflow start payload.</param>
	/// <param name="allowedRoots"><see cref="SshOptions.AllowedLocalRoots"/>.</param>
	/// <param name="intent">Whether the transfer reads or writes the file.</param>
	/// <returns>The canonical path, with links followed, that the transfer may open.</returns>
	/// <exception cref="StepFailureException">Thrown when the path is not allowed, or names a folder or a root that a download would write to.</exception>
	internal static string ResolveLocalPath(string localPath, IList<string> allowedRoots, ConfinedPathIntent intent)
	{
		// A blank entry names no directory, so it allows nothing.
		ConfinedPathResolver resolver = new(allowedRoots.Where(static root => !string.IsNullOrWhiteSpace(root)));
		string resolved;
		try
		{
			resolved = resolver.Resolve(localPath, intent);
		}
		catch (ConfinedPathException refusal)
		{
			throw new StepFailureException(SshFailureMessages.LocalPathRejected(localPath, refusal), failureDetails: null);
		}

		// A download writes its temporary file beside the target, which for a root is outside every root
		return intent == ConfinedPathIntent.Write && (resolver.IsRoot(resolved) || Directory.Exists(resolved))
			? throw new StepFailureException($"LocalPath '{localPath}' is not allowed: it is a folder or a configured root, where no file is written.", failureDetails: null)
			: resolved;
	}

	/// <summary>Builds the failure of an inline download whose file is larger than <see cref="SshOptions.MaxInlineTransferBytes"/>.</summary>
	/// <param name="remotePath">The remote file path.</param>
	/// <param name="relation">How the file relates to the limit, ending in the verb that precedes the option name.</param>
	/// <returns>The failure to throw.</returns>
	private StepFailureException InlineDownloadTooLarge(string remotePath, string relation)
		=> new(
			$"Remote file '{remotePath}' {relation} SshOptions.MaxInlineTransferBytes ({_sshOptions.MaxInlineTransferBytes}). Use LocalPath instead.",
			failureDetails: null);

	/// <summary>Ensures every parent directory of <paramref name="remotePath"/> exists, creating any that are missing.</summary>
	/// <param name="client">The connected SFTP client.</param>
	/// <param name="remotePath">The remote file path whose parent directories must exist.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <remarks>
	/// Path separators are normalized to <c>/</c> before walking segments, since workflows in this solution run on
	/// Windows workers and a caller may supply a Windows-style path by habit.
	/// </remarks>
	private static async Task EnsureRemoteDirectoryAsync(SftpClient client, string remotePath, CancellationToken cancellationToken)
	{
		string normalized = remotePath.Replace('\\', '/');
		int lastSlash = normalized.LastIndexOf('/');
		if (lastSlash <= 0)
		{
			return;
		}

		string directory = normalized[..lastSlash];
		if (string.IsNullOrEmpty(directory) || await client.ExistsAsync(directory, cancellationToken).ConfigureAwait(false))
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
			if (!await client.ExistsAsync(path, cancellationToken).ConfigureAwait(false))
			{
				await client.CreateDirectoryAsync(path, cancellationToken).ConfigureAwait(false);
			}
		}
	}
}
