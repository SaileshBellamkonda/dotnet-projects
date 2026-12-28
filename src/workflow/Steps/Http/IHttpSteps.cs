// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http;

/// <summary>Workflow steps that call an HTTP API through a named connection.</summary>
public interface IHttpSteps
{
	/// <summary>Sends one HTTP request to the service of a connection and returns the answer.</summary>
	/// <param name="request">What to send, and through which connection.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status, the headers and the body of the answer, without the secrets of the connection.</returns>
	/// <exception cref="StepFailureException">
	/// A header, a body or a limit of <paramref name="request"/> cannot be used (nothing is sent), the connection cannot be used, the path is refused, the service cannot be reached, the answer is larger than a limit, or the answer is an error
	/// status and <see cref="HttpSendRequestV1.FailOnError"/> is set. A failure of the connection holds the connection, the reason and the status only.
	/// </exception>
	[Step(Name = "Http/Send", Version = "V1", Label = "Send an HTTP request",
		Description = "Sends a text, JSON, form or multipart request to the service of a named connection.", ConnectionsMarked = true)]
	Task<HttpResultV1> SendV1Async(HttpSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Writes the body of the answer to a <c>GET</c> request to a file on the worker, without holding it in memory.</summary>
	/// <param name="request">What to download, through which connection, and where to put it.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the download.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status, the headers, the path, the size and the digest of the file.</returns>
	/// <remarks>A download that fails leaves no file behind and an existing file as it was.</remarks>
	/// <exception cref="StepFailureException">
	/// The local path is refused or exists and may not be replaced, or a header or a limit of <paramref name="request"/> cannot be used (nothing is sent), the
	/// connection cannot be used, the path is refused, the service cannot be reached or answers with a status outside 2xx, or the body is larger than the
	/// limit of the connection or takes too long.
	/// </exception>
	[Step(Name = "Http/Download", Version = "V1", Label = "Download a file over HTTP",
		Description = "Writes the answer to a GET request to the service of a named connection into a file below an allowed folder.", ConnectionsMarked = true)]
	Task<HttpDownloadResultV1> DownloadV1Async(HttpDownloadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Sends a file of the worker as the body of one HTTP request and returns the answer.</summary>
	/// <param name="request">Which file to send, how, and through which connection.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status, the headers and the body of the answer, without the secrets of the connection.</returns>
	/// <exception cref="StepFailureException">
	/// The local path is refused or names no file, or a header or a limit of <paramref name="request"/> cannot be used (nothing is sent), the connection
	/// cannot be used or refuses the size of the file, the path is refused, the service cannot be reached, the answer is larger than a limit, or the answer
	/// is an error status and <see cref="HttpUploadRequestV1.FailOnError"/> is set.
	/// </exception>
	[Step(Name = "Http/Upload", Version = "V1", Label = "Upload a file over HTTP",
		Description = "Sends a file from below an allowed folder to the service of a named connection.", ConnectionsMarked = true)]
	Task<HttpResultV1> UploadV1Async(HttpUploadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
