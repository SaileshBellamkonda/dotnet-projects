// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Http.Internal;

/// <summary>The steps that move a file, without holding it in memory.</summary>
internal sealed partial class HttpSteps
{
	private const int FILE_BUFFER_SIZE = 81_920;

	private const UnixFileMode PERMISSION_BITS =
		UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
		| UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

	// The default time limit of a connection, and the longest it takes
	private static readonly TimeSpan _defaultBodyTime = TimeSpan.FromSeconds(100);
	private static readonly TimeSpan _longestBodyTime = TimeSpan.FromDays(1);

	/// <inheritdoc />
	public Task<HttpDownloadResultV1> DownloadV1Async(HttpDownloadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Http/Download", "http_download", () => DownloadAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<HttpResultV1> UploadV1Async(HttpUploadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Http/Upload", "http_upload", () => UploadAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	private async Task<HttpDownloadResultV1> DownloadAsync(HttpDownloadRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		HttpRequestFactory.CheckLimits(request.Timeout, request.MaxResponseBytes, idempotencyKey: null);

		// Checked before anything is sent
		ConfinedPathResolver resolver = Resolver();
		string destination = ResolveDestination(resolver, request);

		(ConnectionDefinition connection, HttpClient client, Uri address) =
			await ConnectAsync(request.Connection, HttpRequestFactory.PathAndQuery(request.Path, request.Query), stepName, cancellationToken).ConfigureAwait(false);

		using HttpRequestMessage message = HttpRequestFactory.Create(HttpMethod.Get, address, request.Headers);
		HttpRequestFactory.SetOptions(message, idempotencyKey: null, request.Timeout, request.MaxResponseBytes);
		message.Options.Set(ConnectionRequestOptions.Streaming, true);

		HttpResponseMessage response;
		try
		{
			response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (IsTransportFailure(exception))
		{
			throw await UnreachableAsync("Http/Download", connection, message, exception, cancellationToken).ConfigureAwait(false);
		}

		using (response)
		{
			if (!response.IsSuccessStatusCode)
			{
				throw ErrorAnswer(connection, response);
			}

			// Made before the file is written, so that nothing can fail the step once the file is in place
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
			Dictionary<string, string> headers = HttpResultReader.Headers(response, connection, redaction);
			string? contentType = response.Content.Headers.ContentType is { } type ? redaction.Redact(type.ToString()) : null;

			using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			time.CancelAfter(BodyTime(request.Timeout, connection));

			async Task CopyAsync(Stream file, CancellationToken token)
			{
				// Resolved again once the temporary file exists, so that a folder that became a link since the first check gets no content
				if (!string.Equals(ResolveDestination(resolver, request), destination, StringComparison.Ordinal))
				{
					throw Refused("Http/Download found that the local path changed while the step ran.");
				}

				Stream body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
				byte[] buffer = ArrayPool<byte>.Shared.Rent(FILE_BUFFER_SIZE);
				try
				{
					while (true)
					{
						int read;
						try
						{
							read = await body.ReadAsync(buffer, token).ConfigureAwait(false);
						}
						catch (Exception exception) when (IsTransportFailure(exception))
						{
							// Only the reading is the service's: a failure to write the file is not logged as one of the connection
							throw await UnreachableAsync("Http/Download", connection, message, exception, token).ConfigureAwait(false);
						}

						if (read == 0)
						{
							return;
						}

						hash.AppendData(buffer, 0, read);
						await file.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
					}
				}
				finally
				{
					ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
				}
			}

			long byteCount;
			try
			{
				byteCount = await AtomicFileWriter.WriteAsync(
					destination, request.Overwrite, newFile => ReplacedMode(destination, newFile), CopyAsync, time.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (time.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
			{
				throw new ConnectionException(connection.Name, ConnectionFailureReason.Timeout) { StatusCode = (int)response.StatusCode };
			}

			return new HttpDownloadResultV1(
				(int)response.StatusCode, headers, destination, byteCount, Convert.ToHexStringLower(hash.GetHashAndReset()), contentType);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The message disposes its content, and the content its stream.")]
	private async Task<HttpResultV1> UploadAsync(HttpUploadRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		HttpRequestFactory.CheckLimits(request.Timeout, maxResponseBytes: null, request.IdempotencyKey);
		HttpMethod method = HttpRequestFactory.ReadMethod(request.Method);
		MediaTypeHeaderValue type = HttpRequestFactory.ContentType(request.ContentType ?? "application/octet-stream");

		ConfinedPathResolver resolver = Resolver();
		string path = ResolveSource(resolver, request.LocalPath);

		(ConnectionDefinition connection, HttpClient client, Uri address) =
			await ConnectAsync(request.Connection, HttpRequestFactory.PathAndQuery(request.Path, request.Query), stepName, cancellationToken).ConfigureAwait(false);

		using HttpRequestMessage message = HttpRequestFactory.Create(method, address, request.Headers);
		HttpRequestFactory.SetOptions(message, request.IdempotencyKey, request.Timeout, maxResponseBytes: null);

		// Resolved again right before it is opened, as the lookup of the connection took time
		if (!string.Equals(ResolveSource(resolver, request.LocalPath), path, StringComparison.Ordinal))
		{
			throw Refused("Http/Upload found that the local path changed while the step ran.");
		}

		StreamContent content = new(new FileStream(
			path, FileMode.Open, FileAccess.Read, FileShare.Read, FILE_BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan));
		content.Headers.ContentType = type;
		message.Content = content;

		return await ExchangeAsync("Http/Upload", client, connection, message, request.FailOnError, cancellationToken).ConfigureAwait(false);
	}

	private ConfinedPathResolver Resolver() => new(options.AllowedRoots.Where(static root => !string.IsNullOrWhiteSpace(root)));

	// The refusal names the reason only: the path as given is in the input, and a link target is not the workflow's to read
	private static string Resolve(ConfinedPathResolver resolver, string localPath, ConfinedPathIntent intent, string step)
	{
		try
		{
			return resolver.Resolve(localPath, intent);
		}
		catch (ConfinedPathException refusal)
		{
			throw Refused($"{step} may not use the local path ({refusal.Reason}).");
		}
	}

	private static string ResolveSource(ConfinedPathResolver resolver, string localPath)
	{
		string path = Resolve(resolver, localPath, ConfinedPathIntent.Read, "Http/Upload");
		return File.Exists(path) ? path : throw Refused("Http/Upload found no file at the local path.");
	}

	private static string ResolveDestination(ConfinedPathResolver resolver, HttpDownloadRequestV1 request)
	{
		string destination = Resolve(resolver, request.LocalPath, ConfinedPathIntent.Write, "Http/Download");

		// The temporary file lies beside its target, which for a root is outside every root
		if (Path.EndsInDirectorySeparator(destination) || resolver.IsRoot(destination) || Directory.Exists(destination))
		{
			throw Refused("Http/Download writes no file to a folder or a configured root.");
		}

		if (!Directory.Exists(Path.GetDirectoryName(destination)))
		{
			throw Refused("Http/Download found no folder for the local path.");
		}

		return request.Overwrite || !File.Exists(destination)
			? destination
			: throw Refused("Http/Download found a file at the local path, which it may not replace.");
	}

	// A replaced file keeps its permissions, so that the download is no wider than what was there
	private static UnixFileMode ReplacedMode(string destination, UnixFileMode newFile)
		=> !OperatingSystem.IsWindows() && File.Exists(destination) ? File.GetUnixFileMode(destination) & PERMISSION_BITS : newFile;

	// A streamed body is read after the time limit of the connection has ended with the headers, so the step keeps its own
	private static TimeSpan BodyTime(TimeSpan? requested, ConnectionDefinition connection)
	{
		TimeSpan time = requested
			?? (TimeSpan.TryParse(connection.GetOptional("Timeout"), CultureInfo.InvariantCulture, out TimeSpan set) ? set : _defaultBodyTime);
		return time < _longestBodyTime ? time : _longestBodyTime;
	}
}
