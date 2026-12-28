// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The input of the <c>Http/Download</c> step, which sends a <c>GET</c> request and writes the body of the answer to a file.</summary>
/// <param name="Connection">The name of an <c>http</c> connection.</param>
/// <param name="Path">The path below the address of the connection, which may hold a query. A full address is refused.</param>
/// <param name="LocalPath">
/// The absolute path of the file to write on the worker, below one of <see cref="HttpStepOptions.AllowedRoots"/>. Its folder has to exist. A folder or a
/// configured root is refused.
/// </param>
/// <param name="Query">Query parameters, appended with their names and values escaped.</param>
/// <param name="Headers">Request headers, with the same ones refused as in <see cref="HttpSendRequestV1"/>.</param>
public sealed record HttpDownloadRequestV1(
	[ConnectionName("http")] string Connection,
	string Path,
	string LocalPath,
	IReadOnlyDictionary<string, string>? Query = null,
	IReadOnlyDictionary<string, string>? Headers = null)
{
	/// <summary>Gets a value indicating whether an existing file is replaced.</summary>
	/// <value><see langword="false"/> by default, so an existing file fails the step and nothing is sent.</value>
	public bool Overwrite { get; init; }

	/// <summary>Gets the time limit of the request, which the body of the answer has again once the headers arrived.</summary>
	/// <value>A positive time, or <see langword="null"/> for the limit of the connection.</value>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets the most bytes to download.</summary>
	/// <value>A positive number that lowers the <c>MaxResponseBytes</c> limit of the connection, or <see langword="null"/>.</value>
	public int? MaxResponseBytes { get; init; }
}
