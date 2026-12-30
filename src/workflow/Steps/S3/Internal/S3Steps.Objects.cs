// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Amazon.S3;
using Amazon.S3.Model;

namespace GoldBull.Workflow.Steps.S3.Internal;

/// <summary>List, Delete and SignedLink.</summary>
internal sealed partial class S3Steps
{
	private const char WILDCARD = '*';

	/// <inheritdoc/>
	public Task<S3ListResultV1> ListV1Async(S3ListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync("list", request.Connection, context, call => ListAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<S3DeleteResultV1> DeleteV1Async(S3DeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync("delete", request.Connection, context, call => DeleteAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<S3SignedLinkResultV1> SignedLinkV1Async(
		S3SignedLinkRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync("signed link", request.Connection, context, call => SignAsync(request, call, cancellationToken), cancellationToken);
	}

	private async Task<S3ListResultV1> ListAsync(S3ListRequestV1 request, Call call, CancellationToken cancellationToken)
	{
		RequireBucket(request.Connection, request.Bucket);
		string prefix = request.Prefix ?? string.Empty;
		if (prefix.StartsWith('/') || HasParentSegment(prefix))
		{
			throw Refused("A Prefix does not start with '/' and has no '..' segment.");
		}

		RequireAllowedPrefix($"{request.Bucket}/{prefix}");
		if (request.MaxEntries <= 0)
		{
			throw Refused("MaxEntries must be greater than zero.");
		}

		using AmazonS3Client client = await OpenAsync(call, cancellationToken).ConfigureAwait(false);
		ListObjectsV2Response response = await client.ListObjectsV2Async(
			new ListObjectsV2Request
			{
				BucketName = request.Bucket,
				Prefix = prefix,
				MaxKeys = Math.Min(request.MaxEntries ?? options.MaxListEntries, options.MaxListEntries),
				ContinuationToken = request.ContinuationToken,
			},
			cancellationToken).ConfigureAwait(false);

		// The client leaves the collection out when the store names no object
		List<S3EntryV1> entries =
		[
			.. (response.S3Objects ?? []).Select(static found => new S3EntryV1(
				found.Key,
				found.Size ?? 0,
				found.LastModified is { } modified ? new DateTimeOffset(modified.ToUniversalTime()) : default)),
		];
		bool truncated = response.IsTruncated ?? false;
		return new S3ListResultV1(entries, truncated, truncated ? response.NextContinuationToken : null);
	}

	// The store answers the same whether or not the object was there
	private async Task<S3DeleteResultV1> DeleteAsync(S3DeleteRequestV1 request, Call call, CancellationToken cancellationToken)
	{
		RequireObject(request.Connection, request.Bucket, request.Key);

		using AmazonS3Client client = await OpenAsync(call, cancellationToken).ConfigureAwait(false);
		_ = await client.DeleteObjectAsync(request.Bucket, request.Key, cancellationToken).ConfigureAwait(false);
		return new S3DeleteResultV1(request.Bucket, request.Key);
	}

	private async Task<S3SignedLinkResultV1> SignAsync(S3SignedLinkRequestV1 request, Call call, CancellationToken cancellationToken)
	{
		RequireObject(request.Connection, request.Bucket, request.Key);
		if (request.Write && !options.AllowWriteLinks)
		{
			throw Refused("A link that writes needs S3StepOptions.AllowWriteLinks.");
		}

		TimeSpan lifetime = request.LifetimeSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : options.DefaultLinkLifetime;
		if (lifetime < TimeSpan.FromSeconds(1) || lifetime > options.MaxLinkLifetime)
		{
			throw Refused(
				$"The lifetime of a link is from 1 to {(long)options.MaxLinkLifetime.TotalSeconds} seconds (S3StepOptions.MaxLinkLifetime).");
		}

		using AmazonS3Client client = await OpenAsync(call, cancellationToken).ConfigureAwait(false);
		DateTime expires = DateTime.UtcNow + lifetime;
		string url = await client.GetPreSignedURLAsync(new GetPreSignedUrlRequest
		{
			BucketName = request.Bucket,
			Key = request.Key,
			Verb = request.Write ? HttpVerb.PUT : HttpVerb.GET,
			Expires = expires,
			// The client signs an https address unless it is told otherwise
			Protocol = client.Config.ServiceURL?.StartsWith("http:", StringComparison.OrdinalIgnoreCase) == true ? Protocol.HTTP : Protocol.HTTPS,
		}).ConfigureAwait(false);
		return new S3SignedLinkResultV1(new Uri(url), new DateTimeOffset(expires));
	}

	// Every key that starts with the prefix has to be allowed, which only an entry ending in '*' can say
	private void RequireAllowedPrefix(string destination)
	{
		if (!options.AllowedDestinations.Any(entry => entry.EndsWith(WILDCARD)
			&& destination.AsSpan().StartsWith(entry.AsSpan(0, entry.Length - 1), StringComparison.Ordinal)))
		{
			throw Refused(
				$"The keys below '{destination}' are not all listed in S3StepOptions.AllowedDestinations: a list needs an entry that ends in '*'.");
		}
	}
}
