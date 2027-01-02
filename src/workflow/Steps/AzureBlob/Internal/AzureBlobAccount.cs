// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Storage;
using Azure.Storage.Blobs;

namespace GoldBull.Workflow.Steps.AzureBlob.Internal;

/// <summary>The client of an account and what signs its links.</summary>
/// <param name="Client">The client.</param>
/// <param name="Key">The account key of the connection string, or <see langword="null"/> when the connection names none.</param>
/// <param name="UsesCredential">Whether the client signs in with the credential the host registered.</param>
internal sealed record AzureBlobAccount(BlobServiceClient Client, StorageSharedKeyCredential? Key, bool UsesCredential);
