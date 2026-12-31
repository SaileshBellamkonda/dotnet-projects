// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>The input of <c>S3/Get</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>s3</c>.</param>
/// <param name="Bucket">The bucket.</param>
/// <param name="Key">The key of the object. It does not start with <c>/</c> and has no <c>..</c> segment.</param>
/// <param name="DestinationPath">A file of the worker to write, below one of <see cref="S3StepOptions.AllowedRoots"/>, or <see langword="null"/> to return the content in the result.</param>
/// <param name="AsBase64">Whether content in the result is Base64. Otherwise the object has to hold UTF-8 text.</param>
/// <param name="Overwrite">Whether an existing file may be replaced.</param>
public sealed record S3GetRequestV1(
	[ConnectionName("s3")] string Connection,
	string Bucket,
	string Key,
	string? DestinationPath = null,
	bool AsBase64 = false,
	bool Overwrite = false) : BaseInput;
