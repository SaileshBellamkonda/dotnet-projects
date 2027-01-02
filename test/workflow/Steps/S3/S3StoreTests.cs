// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.S3;

/// <summary>The steps against a real S3 compatible server.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Docker")]
public sealed class S3StoreTests(S3StoreFixture store) : IClassFixture<S3StoreFixture>
{
	[Fact]
	public async Task PutV1Async_ThenGetV1Async_ReturnsTheContent()
	{
		await using ServiceProvider provider = Services();

		S3PutResultV1 put = await provider.PutAsync(new S3PutRequestV1(S3StepsHost.NAME, "data", "round/a.txt", Text: "hello")).ConfigureAwait(true);
		S3GetResultV1 got = await provider.GetAsync(new S3GetRequestV1(S3StepsHost.NAME, "data", "round/a.txt")).ConfigureAwait(true);

		// The SHA-256 digest of the five bytes of "hello".
		Assert.Equal("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", put.Sha256);
		Assert.Equal(("hello", 5L, put.Sha256), (got.Content, got.Size, got.Sha256));
	}

	// The second write has to be refused by the store: a store that ignores the condition would replace the object in silence.
	[Fact]
	public async Task PutV1Async_ExistingObjectWithoutOverwrite_KeepsTheFirstContent()
	{
		await using ServiceProvider provider = Services();
		S3PutRequestV1 first = new(S3StepsHost.NAME, "data", "once/a.txt", Text: "one");
		_ = await provider.PutAsync(first).ConfigureAwait(true);

		_ = await provider.PutAsync(first).ConfigureAwait(true);
		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.PutAsync(first with { Text = "two" })).ConfigureAwait(true);

		S3GetResultV1 got = await provider.GetAsync(new S3GetRequestV1(S3StepsHost.NAME, "data", "once/a.txt")).ConfigureAwait(true);
		Assert.Equal("one", got.Content);
	}

	[Fact]
	public async Task PutV1Async_AndGetV1Async_WithFiles_CopyTheContent()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("s3-step-");
		try
		{
			string source = Path.Combine(folder.FullName, "in.bin");
			string target = Path.Combine(folder.FullName, "out.bin");
			byte[] content = new byte[200_000];
			System.Security.Cryptography.RandomNumberGenerator.Fill(content);
			await File.WriteAllBytesAsync(source, content, TestContext.Current.CancellationToken).ConfigureAwait(true);
			await using ServiceProvider provider = S3StepsHost.Services(store.RequireConnection(), options =>
			{
				options.AllowedDestinations.Add("data/*");
				options.AllowedRoots.Add(folder.FullName);
			});

			S3PutResultV1 put = await provider.PutAsync(new S3PutRequestV1(S3StepsHost.NAME, "data", "files/a.bin", LocalPath: source)).ConfigureAwait(true);
			S3GetResultV1 got = await provider.GetAsync(new S3GetRequestV1(S3StepsHost.NAME, "data", "files/a.bin", target)).ConfigureAwait(true);

			Assert.Equal(content, await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken).ConfigureAwait(true));
			Assert.Equal((200_000L, put.Sha256, null), (got.Size, got.Sha256, got.Content));
			_ = await Assert.ThrowsAsync<StepFailureException>(
				() => provider.GetAsync(new S3GetRequestV1(S3StepsHost.NAME, "data", "files/a.bin", target))).ConfigureAwait(true);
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
		_ = await provider.PutAsync(new S3PutRequestV1(S3StepsHost.NAME, "data", "bytes/a.bin", ContentBase64: "//4=", Overwrite: true)).ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.GetAsync(new S3GetRequestV1(S3StepsHost.NAME, "data", "bytes/a.bin"))).ConfigureAwait(true);
		S3GetResultV1 got = await provider.GetAsync(new S3GetRequestV1(S3StepsHost.NAME, "data", "bytes/a.bin", AsBase64: true)).ConfigureAwait(true);

		Assert.Equal("//4=", got.Content);
	}

	[Fact]
	public async Task ListV1Async_MoreObjectsThanAsked_GoesOnWithTheToken()
	{
		await using ServiceProvider provider = Services();
		foreach (string name in (string[])["a", "b", "c"])
		{
			_ = await provider.PutAsync(new S3PutRequestV1(S3StepsHost.NAME, "data", $"list/{name}", Text: name, Overwrite: true)).ConfigureAwait(true);
		}

		S3ListResultV1 first = await provider.ListAsync(new S3ListRequestV1(S3StepsHost.NAME, "data", "list/", MaxEntries: 2)).ConfigureAwait(true);
		S3ListResultV1 second = await provider.ListAsync(
			new S3ListRequestV1(S3StepsHost.NAME, "data", "list/", MaxEntries: 2, ContinuationToken: first.ContinuationToken)).ConfigureAwait(true);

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
		_ = await provider.PutAsync(new S3PutRequestV1(S3StepsHost.NAME, "data", "gone/a", Text: "x", Overwrite: true)).ConfigureAwait(true);
		S3DeleteRequestV1 request = new(S3StepsHost.NAME, "data", "gone/a");

		_ = await provider.DeleteAsync(request).ConfigureAwait(true);
		_ = await provider.DeleteAsync(request).ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.GetAsync(new S3GetRequestV1(S3StepsHost.NAME, "data", "gone/a"))).ConfigureAwait(true);
	}

	// A link is used without any key, so the store alone decides whether it holds.
	[Fact]
	public async Task SignedLinkV1Async_ReadAndWriteLinks_WorkAndAChangedSignatureDoesNot()
	{
		await using ServiceProvider provider = S3StepsHost.Services(store.RequireConnection(), static options =>
		{
			options.AllowedDestinations.Add("data/*");
			options.AllowWriteLinks = true;
		});
		using HttpClient client = new();

		S3SignedLinkResultV1 write = await provider.SignedLinkAsync(new S3SignedLinkRequestV1(S3StepsHost.NAME, "data", "link/a", Write: true)).ConfigureAwait(true);
		using StringContent body = new("written by link");
		using HttpResponseMessage written = await client.PutAsync(write.Url, body, TestContext.Current.CancellationToken).ConfigureAwait(true);
		S3SignedLinkResultV1 read = await provider.SignedLinkAsync(new S3SignedLinkRequestV1(S3StepsHost.NAME, "data", "link/a")).ConfigureAwait(true);
		string got = await client.GetStringAsync(read.Url, TestContext.Current.CancellationToken).ConfigureAwait(true);
		string signature = read.Url.AbsoluteUri;
		char last = signature[^1] == '0' ? '1' : '0';
		using HttpResponseMessage refused = await client.GetAsync(new Uri($"{signature[..^1]}{last}"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, written.StatusCode);
		Assert.Equal("written by link", got);
		Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
	}

	private ServiceProvider Services()
		=> S3StepsHost.Services(store.RequireConnection(), static options => options.AllowedDestinations.Add("data/*"));
}
