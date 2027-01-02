// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Amazon.Runtime;
using Amazon.S3;

using GoldBull.Workflow.Steps.Emulators;

namespace GoldBull.Workflow.Steps.S3;

/// <summary>One SeaweedFS container with a bucket, for the tests of a class.</summary>
/// <remarks>Without a Docker engine nothing starts and every test that asks for the store skips.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class S3StoreFixture : IAsyncLifetime
{
	private SeaweedFsEmulator? _emulator;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_emulator = await SeaweedFsEmulator.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		if (_emulator.SkipReason is not null)
		{
			return;
		}

		AmazonS3Config config = new() { ServiceURL = _emulator.ServiceUrl.ToString(), ForcePathStyle = true };
		using AmazonS3Client client = new(new BasicAWSCredentials(SeaweedFsEmulator.AccessKey, SeaweedFsEmulator.SecretKey), config);
		_ = await client.PutBucketAsync("data", TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_emulator is not null)
		{
			await _emulator.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>The settings of a connection to the store, or skips the calling test when no Docker engine answers.</summary>
	internal Dictionary<string, string?> RequireConnection()
	{
		if (_emulator!.SkipReason is not null)
		{
			Assert.Skip(_emulator.SkipReason);
		}

		return S3StepsHost.Connection(
			_emulator.ServiceUrl.ToString(),
			("Auth:AccessKeyId", SeaweedFsEmulator.AccessKey),
			("Auth:SecretAccessKey", SeaweedFsEmulator.SecretKey));
	}
}
