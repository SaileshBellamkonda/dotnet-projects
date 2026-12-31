// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>The steps against Azurite, the Azure Storage emulator.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Docker")]
public sealed class AzureBlobStoreTests(AzureBlobStoreFixture store) : IClassFixture<AzureBlobStoreFixture>
{
	[Fact]
	public async Task PutV1Async_ThenGetV1Async_ReturnsTheContent()
	{
		await using ServiceProvider provider = Services();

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
		await using ServiceProvider provider = Services();
		AzureBlobPutRequestV1 first = new(AzureBlobStepsHost.NAME, "data", "once/a.txt", Text: "one");
		_ = await provider.PutAsync(first).ConfigureAwait(true);

		_ = await provider.PutAsync(first).ConfigureAwait(true);
		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.PutAsync(first with { Text = "two" })).ConfigureAwait(true);

		AzureBlobGetResultV1 got = await provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "once/a.txt")).ConfigureAwait(true);
		Assert.Equal("one", got.Content);
	}

	[Fact]
	public async Task PutV1Async_AndGetV1Async_WithFiles_CopyTheContent()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("blob-step-");
		try
		{
			string source = Path.Combine(folder.FullName, "in.bin");
			string target = Path.Combine(folder.FullName, "out.bin");
			byte[] content = new byte[200_000];
			System.Security.Cryptography.RandomNumberGenerator.Fill(content);
			await File.WriteAllBytesAsync(source, content, TestContext.Current.CancellationToken).ConfigureAwait(true);
			await using ServiceProvider provider = AzureBlobStepsHost.Services(store.RequireConnection(), options =>
			{
				options.AllowedDestinations.Add("data/*");
				options.AllowedRoots.Add(folder.FullName);
			});

			AzureBlobPutResultV1 put = await provider.PutAsync(new AzureBlobPutRequestV1(AzureBlobStepsHost.NAME, "data", "files/a.bin", LocalPath: source)).ConfigureAwait(true);
			AzureBlobGetResultV1 got = await provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "files/a.bin", target)).ConfigureAwait(true);

			Assert.Equal(content, await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken).ConfigureAwait(true));
			Assert.Equal((200_000L, put.Sha256, null), (got.Size, got.Sha256, got.Content));
			_ = await Assert.ThrowsAsync<StepFailureException>(
				() => provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "files/a.bin", target))).ConfigureAwait(true);
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Fact]
	public async Task GetV1Async_BytesThatAreNoText_NeedAsBase64()
	{
		await using ServiceProvider provider = Services();
		_ = await provider.PutAsync(new AzureBlobPutRequestV1(AzureBlobStepsHost.NAME, "data", "bytes/a.bin", ContentBase64: "//4=", Overwrite: true)).ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "bytes/a.bin"))).ConfigureAwait(true);
		AzureBlobGetResultV1 got = await provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "bytes/a.bin", AsBase64: true)).ConfigureAwait(true);

		Assert.Equal("//4=", got.Content);
	}

	[Fact]
	public async Task PutV1Async_EmptyContent_IsReadBack()
	{
		await using ServiceProvider provider = Services();

		_ = await provider.PutAsync(new AzureBlobPutRequestV1(AzureBlobStepsHost.NAME, "data", "empty/a", Text: string.Empty, Overwrite: true)).ConfigureAwait(true);
		AzureBlobGetResultV1 got = await provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "empty/a")).ConfigureAwait(true);

		Assert.Equal((0L, string.Empty), (got.Size, got.Content));
	}

	[Fact]
	public async Task ListV1Async_MoreBlobsThanAsked_GoesOnWithTheToken()
	{
		await using ServiceProvider provider = Services();
		foreach (string name in (string[])["a", "b", "c"])
		{
			_ = await provider.PutAsync(new AzureBlobPutRequestV1(AzureBlobStepsHost.NAME, "data", $"list/{name}", Text: name, Overwrite: true)).ConfigureAwait(true);
		}

		AzureBlobListResultV1 first = await provider.ListAsync(new AzureBlobListRequestV1(AzureBlobStepsHost.NAME, "data", "list/", MaxEntries: 2)).ConfigureAwait(true);
		AzureBlobListResultV1 second = await provider.ListAsync(
			new AzureBlobListRequestV1(AzureBlobStepsHost.NAME, "data", "list/", MaxEntries: 2, ContinuationToken: first.ContinuationToken)).ConfigureAwait(true);

		Assert.True(first.Truncated);
		Assert.Equal(["list/a", "list/b"], first.Entries.Select(static entry => entry.Key));
		Assert.All(first.Entries, static entry => Assert.Equal(1, entry.Size));
		Assert.Equal((false, null), (second.Truncated, second.ContinuationToken));
		Assert.Equal("list/c", Assert.Single(second.Entries).Key);
	}

	[Fact]
	public async Task DeleteV1Async_Repeated_Succeeds()
	{
		await using ServiceProvider provider = Services();
		_ = await provider.PutAsync(new AzureBlobPutRequestV1(AzureBlobStepsHost.NAME, "data", "gone/a", Text: "x", Overwrite: true)).ConfigureAwait(true);
		AzureBlobDeleteRequestV1 request = new(AzureBlobStepsHost.NAME, "data", "gone/a");

		_ = await provider.DeleteAsync(request).ConfigureAwait(true);
		_ = await provider.DeleteAsync(request).ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "gone/a"))).ConfigureAwait(true);
	}

	// A link is used without any key, so the account alone decides whether it holds.
	[Fact]
	public async Task SignedLinkV1Async_ReadAndWriteLinks_WorkAndAChangedSignatureDoesNot()
	{
		await using ServiceProvider provider = AzureBlobStepsHost.Services(store.RequireConnection(), static options =>
		{
			options.AllowedDestinations.Add("data/*");
			options.AllowWriteLinks = true;
		});
		using HttpClient client = new();

		AzureBlobSignedLinkResultV1 write = await provider.SignedLinkAsync(new AzureBlobSignedLinkRequestV1(AzureBlobStepsHost.NAME, "data", "link/a", Write: true)).ConfigureAwait(true);
		using HttpRequestMessage put = new(HttpMethod.Put, write.Url) { Content = new StringContent("written by link") };
		// Azure asks every upload which kind of blob it makes.
		put.Headers.Add("x-ms-blob-type", "BlockBlob");
		using HttpResponseMessage written = await client.SendAsync(put, TestContext.Current.CancellationToken).ConfigureAwait(true);
		AzureBlobSignedLinkResultV1 read = await provider.SignedLinkAsync(new AzureBlobSignedLinkRequestV1(AzureBlobStepsHost.NAME, "data", "link/a")).ConfigureAwait(true);
		string got = await client.GetStringAsync(read.Url, TestContext.Current.CancellationToken).ConfigureAwait(true);
		// The permissions are part of what is signed, so a read link cannot be turned into another.
		Uri changed = new(read.Url.AbsoluteUri.Replace("sp=r", "sp=rw", StringComparison.Ordinal));
		using HttpResponseMessage refused = await client.GetAsync(changed, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, written.StatusCode);
		Assert.Equal("written by link", got);
		Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
	}

	private ServiceProvider Services()
		=> AzureBlobStepsHost.Services(store.RequireConnection(), static options => options.AllowedDestinations.Add("data/*"));
}
