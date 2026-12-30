// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

namespace GoldBull.Workflow.Steps.AzureBlob.Internal;

/// <summary>List, Delete and SignedLink.</summary>
internal sealed partial class AzureBlobSteps
{
	private const char WILDCARD = '*';

	private static readonly TimeSpan _clockSkew = TimeSpan.FromMinutes(5);

	/// <inheritdoc/>
	public Task<AzureBlobListResultV1> ListV1Async(AzureBlobListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync("list", request.Connection, context, call => ListAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<AzureBlobDeleteResultV1> DeleteV1Async(AzureBlobDeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync("delete", request.Connection, context, call => DeleteAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<AzureBlobSignedLinkResultV1> SignedLinkV1Async(
		AzureBlobSignedLinkRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync("signed link", request.Connection, context, call => SignAsync(request, call, cancellationToken), cancellationToken);
	}

	private async Task<AzureBlobListResultV1> ListAsync(AzureBlobListRequestV1 request, Call call, CancellationToken cancellationToken)
	{
		RequireContainer(request.Connection, request.Container);
		string prefix = request.Prefix ?? string.Empty;
		if (prefix.StartsWith('/') || HasParentSegment(prefix))
		{
			throw Refused("A Prefix does not start with '/' and has no '..' segment.");
		}

		RequireAllowedPrefix($"{request.Container}/{prefix}");
		if (request.MaxEntries <= 0)
		{
			throw Refused("MaxEntries must be greater than zero.");
		}

		BlobContainerClient container = await OpenAsync(call, request.Container, cancellationToken).ConfigureAwait(false);
		int count = Math.Min(request.MaxEntries ?? options.MaxListEntries, options.MaxListEntries);

		// One page is one call; the account can return fewer than asked and still have more
		await foreach (Page<BlobItem> page in container
			.GetBlobsAsync(new GetBlobsOptions { Prefix = prefix }, cancellationToken)
			.AsPages(request.ContinuationToken, count)
			.ConfigureAwait(false))
		{
			List<AzureBlobEntryV1> entries =
			[
				.. page.Values.Select(static found => new AzureBlobEntryV1(
					found.Name,
					found.Properties.ContentLength ?? 0,
					found.Properties.LastModified ?? default)),
			];
			string? token = string.IsNullOrEmpty(page.ContinuationToken) ? null : page.ContinuationToken;
			return new AzureBlobListResultV1(entries, token is not null, token);
		}

		return new AzureBlobListResultV1([], Truncated: false);
	}

	// A blob that is not there is already deleted
	private async Task<AzureBlobDeleteResultV1> DeleteAsync(AzureBlobDeleteRequestV1 request, Call call, CancellationToken cancellationToken)
	{
		RequireObject(request.Connection, request.Container, request.Key);

		BlobContainerClient container = await OpenAsync(call, request.Container, cancellationToken).ConfigureAwait(false);
		try
		{
			_ = await container.GetBlobClient(request.Key).DeleteAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		// A container that is not there is not the same, and stays a failure
		catch (RequestFailedException exception) when (exception.ErrorCode == BlobErrorCode.BlobNotFound)
		{
			// Nothing is left to delete.
		}

		return new AzureBlobDeleteResultV1(request.Container, request.Key);
	}

	private async Task<AzureBlobSignedLinkResultV1> SignAsync(AzureBlobSignedLinkRequestV1 request, Call call, CancellationToken cancellationToken)
	{
		RequireObject(request.Connection, request.Container, request.Key);
		if (request.Write && !options.AllowWriteLinks)
		{
			throw Refused("A link that writes needs AzureBlobStepOptions.AllowWriteLinks.");
		}

		TimeSpan lifetime = request.LifetimeSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : options.DefaultLinkLifetime;
		if (lifetime < TimeSpan.FromSeconds(1) || lifetime > options.MaxLinkLifetime)
		{
			throw Refused(
				$"The lifetime of a link is from 1 to {(long)options.MaxLinkLifetime.TotalSeconds} seconds (AzureBlobStepOptions.MaxLinkLifetime).");
		}

		BlobContainerClient container = await OpenAsync(call, request.Container, cancellationToken).ConfigureAwait(false);
		BlobClient blob = container.GetBlobClient(request.Key);

		// A signature holds whole seconds, so the result says what the link says
		DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
		DateTimeOffset expires = now + TimeSpan.FromSeconds((long)lifetime.TotalSeconds);
		BlobSasBuilder link = LinkBuilder(blob.Uri, request.Container, request.Key, request.Write, expires);
		AzureBlobAccount account = call.Account!;

		if (account.Key is { } shared)
		{
			return new AzureBlobSignedLinkResultV1(Signed(blob.Uri, link.ToSasQueryParameters(shared)), expires);
		}

		// A development connection string names no key, but the client has it
		if (blob.CanGenerateSasUri)
		{
			return new AzureBlobSignedLinkResultV1(blob.GenerateSasUri(link), expires);
		}

		if (!account.UsesCredential)
		{
			throw Refused(
				$"The connection '{call.ConnectionName}' cannot sign a link: its ConnectionString holds no account key.");
		}

		// Back dated, so that a clock that is a little ahead does not make the key one of the future
		Response<UserDelegationKey> key = await account.Client.GetUserDelegationKeyAsync(now - _clockSkew, expires, cancellationToken).ConfigureAwait(false);
		return new AzureBlobSignedLinkResultV1(Signed(blob.Uri, link.ToSasQueryParameters(key.Value, account.Client.AccountName)), expires);
	}

	/// <summary>Describes a link to one blob.</summary>
	/// <param name="address">The address of the blob.</param>
	/// <param name="container">The container of the blob.</param>
	/// <param name="name">The name of the blob.</param>
	/// <param name="write">Whether the link writes the blob instead of reading it.</param>
	/// <param name="expires">When the link stops working.</param>
	/// <returns>The builder, which either kind of key signs.</returns>
	internal static BlobSasBuilder LinkBuilder(Uri address, string container, string name, bool write, DateTimeOffset expires)
		=> new(write ? BlobSasPermissions.Create | BlobSasPermissions.Write : BlobSasPermissions.Read, expires)
		{
			BlobContainerName = container,
			BlobName = name,
			Resource = "b",
			// An account without TLS is only reached where the options allow it
			Protocol = address.Scheme == Uri.UriSchemeHttps ? SasProtocol.Https : SasProtocol.HttpsAndHttp,
		};

	/// <summary>Adds a signature to the address of a blob.</summary>
	/// <param name="address">The address of the blob, which is kept as it is.</param>
	/// <param name="signature">The signature, of the account key or of a delegated key.</param>
	/// <returns>The link.</returns>
	internal static Uri Signed(Uri address, BlobSasQueryParameters signature)
		=> new UriBuilder(address) { Query = signature.ToString() }.Uri;

	// Every key that starts with the prefix has to be allowed, which only an entry ending in '*' can say
	private void RequireAllowedPrefix(string destination)
	{
		if (!options.AllowedDestinations.Any(entry => entry.EndsWith(WILDCARD)
			&& destination.AsSpan().StartsWith(entry.AsSpan(0, entry.Length - 1), StringComparison.Ordinal)))
		{
			throw Refused(
				$"The keys below '{destination}' are not all listed in AzureBlobStepOptions.AllowedDestinations: a list needs an entry that ends in '*'.");
		}
	}
}
