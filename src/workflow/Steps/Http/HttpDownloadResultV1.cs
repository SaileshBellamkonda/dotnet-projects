// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http;

/// <summary>What the <c>Http/Download</c> step wrote. The secrets of the connection are replaced with <c>[redacted]</c> in the answer, not in the file.</summary>
/// <param name="StatusCode">The HTTP status.</param>
/// <param name="Headers">The headers of the answer, without the ones that carry credentials or cookies; several values are joined with a comma.</param>
/// <param name="LocalPath">The file that was written, as resolved on the worker.</param>
/// <param name="ByteCount">The number of bytes written.</param>
/// <param name="Sha256">The SHA-256 of the written bytes in lower case hexadecimal.</param>
/// <param name="ContentType">The content type of the answer.</param>
public sealed record HttpDownloadResultV1(
	int StatusCode,
	IReadOnlyDictionary<string, string> Headers,
	string LocalPath,
	long ByteCount,
	string Sha256,
	string? ContentType = null);
