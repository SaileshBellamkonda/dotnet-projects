// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Storage.Blobs;

using GoldBull.Workflow.Steps.Emulators;

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>One Azurite container with a blob container, for the tests of a class.</summary>
/// <remarks>Without a Docker engine nothing starts and every test that asks for the account skips.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class AzureBlobStoreFixture : IAsyncLifetime
{
	private AzuriteEmulator? _emulator;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_emulator = await AzuriteEmulator.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		if (_emulator.SkipReason is null)
		{
			_ = await new BlobServiceClient(_emulator.ConnectionString).CreateBlobContainerAsync("data", cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_emulator is not null)
		{
			await _emulator.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>The settings of a connection to the account, or skips the calling test when no Docker engine answers.</summary>
	internal Dictionary<string, string?> RequireConnection()
	{
		if (_emulator!.SkipReason is not null)
		{
			Assert.Skip(_emulator.SkipReason);
		}

		return AzureBlobStepsHost.Connection("http://127.0.0.1", ("ConnectionString", _emulator.ConnectionString));
	}
}
