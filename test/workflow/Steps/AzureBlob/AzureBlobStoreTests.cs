// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>The steps against Azurite, the Azure Storage emulator.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Docker")]
public sealed class AzureBlobStoreTests(AzureBlobStoreFixture store) : IClassFixture<AzureBlobStoreFixture>
{
	[Fact]
	public async Task PutV1Async_ThenGetV1Async_ReturnsTheContent()
	{
		using ServiceProvider provider = Services();

		AzureBlobPutResultV1 put = await provider.PutAsync(new AzureBlobPutRequestV1(AzureBlobStepsHost.NAME, "data", "round/a.txt", Text: "hello")).ConfigureAwait(true);
		AzureBlobGetResultV1 got = await provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "round/a.txt")).ConfigureAwait(true);

		// The SHA-256 digest of the five bytes of "hello".
		Assert.Equal("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", put.Sha256);
		Assert.Equal(("hello", 5L, put.Sha256), (got.Content, got.Size, got.Sha256));
	}

	// The second write has to be refused by the account: one that ignores the condition would replace the object in silence.
	[Fact]
	public async Task PutV1Async_ExistingBlobWithoutOverwrite_KeepsTheFirstContent()
	{
		using ServiceProvider provider = Services();
		AzureBlobPutRequestV1 first = new(AzureBlobStepsHost.NAME, "data", "once/a.txt", Text: "one");
		_ = await provider.PutAsync(first).ConfigureAwait(true);

		_ = await provider.PutAsync(first).ConfigureAwait(true);
		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.PutAsync(first with { Text = "two" })).ConfigureAwait(true);

		AzureBlobGetResultV1 got = await provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "once/a.txt")).ConfigureAwait(true);
		Assert.Equal("one", got.Content);
	}

	private ServiceProvider Services()
		=> AzureBlobStepsHost.Services(store.RequireConnection(), static options => options.AllowedDestinations.Add("data/*"));
}
