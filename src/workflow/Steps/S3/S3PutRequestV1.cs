// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>The input of <c>S3/Put</c>. Exactly one of <paramref name="Text"/>, <paramref name="ContentBase64"/> and <paramref name="LocalPath"/> is set.</summary>
/// <param name="Connection">The name of a connection of type <c>s3</c>.</param>
/// <param name="Bucket">The bucket.</param>
/// <param name="Key">The key of the object. It does not start with <c>/</c> and has no <c>..</c> segment.</param>
/// <param name="Text">Text to store as UTF-8 without a byte order mark.</param>
/// <param name="ContentBase64">Bytes to store, as Base64.</param>
/// <param name="LocalPath">A file of the worker to store, below one of <see cref="S3StepOptions.AllowedRoots"/>.</param>
/// <param name="ContentType">The content type of the object, or <see langword="null"/> for that of the store.</param>
/// <param name="Overwrite">Whether an existing object may be replaced.</param>
public sealed record S3PutRequestV1(
	[ConnectionName("s3")] string Connection,
	string Bucket,
	string Key,
	string? Text = null,
	string? ContentBase64 = null,
	string? LocalPath = null,
	string? ContentType = null,
	bool Overwrite = false) : BaseInput;
