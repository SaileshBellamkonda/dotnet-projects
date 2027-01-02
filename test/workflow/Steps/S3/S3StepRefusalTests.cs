// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>
/// What the steps refuse before they call the store: a destination that the options do not list, a key with <c>..</c> or a leading <c>/</c>,
/// content and link lifetimes over the limits, a write link while none is allowed, and a store without TLS while that is not allowed. The
/// fake store counts the requests, so a refusal that came too late shows.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class S3StepRefusalTests : IDisposable
{
	private const string NAME = S3StepsHost.NAME;

	private readonly FakeS3Server _store = new();

	public void Dispose() => _store.Dispose();

	// The destination is {bucket}/{key}, as S3StepOptions.AllowedDestinations documents.
	[Theory]
	[InlineData(null, "data", "in/a.txt")]
	[InlineData("data/in/*", "data", "out/a.txt")]
	[InlineData("data/in/a.txt", "data", "in/A.txt")]
	[InlineData("other/*", "data", "in/a.txt")]
	public async Task PutV1Async_DestinationNotAllowed_MakesNoCall(string? allowed, string bucket, string key)
	{
		await using ServiceProvider provider = Services(options =>
		{
			options.AllowedDestinations.Clear();
			if (allowed is not null)
			{
				options.AllowedDestinations.Add(allowed);
			}
		});

		await RefusedAsync(() => provider.PutAsync(new S3PutRequestV1(NAME, bucket, key, Text: "x"))).ConfigureAwait(true);
	}

	// A slash in the bucket would move text from the key into the bucket of an allow list entry.
	[Theory]
	[InlineData("data", "")]
	[InlineData("data", "/in/a.txt")]
	[InlineData("data", "in/../secret.txt")]
	[InlineData("data", "..")]
	[InlineData("data", "./secret.txt")]
	[InlineData("data", "in/./a.txt")]
	[InlineData("data", "in\\.")]
	[InlineData("data/in", "a.txt")]
	[InlineData("", "a.txt")]
	public async Task GetV1Async_KeyOrBucketThatCannotBeUsed_MakesNoCall(string bucket, string key)
	{
		await using ServiceProvider provider = Services();

		await RefusedAsync(() => provider.GetAsync(new S3GetRequestV1(NAME, bucket, key))).ConfigureAwait(true);
	}

	// The client drops such a name from the address, and reads the first segment of the key as the bucket.
	[Theory]
	[InlineData(".", "a.txt")]
	[InlineData("..", "a.txt")]
	public async Task PutV1Async_NameThatTheAddressWouldDrop_MakesNoCall(string bucket, string key)
	{
		await using ServiceProvider provider = Services(static options => options.AllowedDestinations.Add("*"));

		await RefusedAsync(() => provider.PutAsync(new S3PutRequestV1(NAME, bucket, key, Text: "x"))).ConfigureAwait(true);
	}

	[Fact]
	public async Task DeleteV1Async_KeyWithParentSegment_MakesNoCall()
	{
		await using ServiceProvider provider = Services();

		await RefusedAsync(() => provider.DeleteAsync(new S3DeleteRequestV1(NAME, "data", "in/../a.txt"))).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("out/", null)]
	[InlineData("in/", 0)]
	[InlineData("in/", -1)]
	public async Task ListV1Async_PrefixOrCountThatCannotBeUsed_MakesNoCall(string prefix, int? maxEntries)
	{
		await using ServiceProvider provider = Services(static options =>
		{
			options.AllowedDestinations.Clear();
			options.AllowedDestinations.Add("data/in/*");
		});

		await RefusedAsync(() => provider.ListAsync(new S3ListRequestV1(NAME, "data", prefix, maxEntries))).ConfigureAwait(true);
	}

	// The default limit of a link is one hour.
	[Theory]
	[InlineData(false, 3601)]
	[InlineData(false, 0)]
	[InlineData(false, -5)]
	[InlineData(true, 60)]
	public async Task SignedLinkV1Async_LifetimeOrWriteNotAllowed_Fails(bool write, int lifetimeSeconds)
	{
		await using ServiceProvider provider = Services();

		await RefusedAsync(() => provider.SignedLinkAsync(new S3SignedLinkRequestV1(NAME, "data", "a.txt", write, lifetimeSeconds))).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null, null)]
	[InlineData("12345678", "MTIzNA==")]
	// Nine bytes of text, one more than the limit, and the same bytes as Base64.
	[InlineData("123456789", null)]
	[InlineData(null, "MTIzNDU2Nzg5")]
	[InlineData(null, "not base64")]
	public async Task PutV1Async_ContentThatCannotBeUsed_MakesNoCall(string? text, string? base64)
	{
		await using ServiceProvider provider = Services(static options => options.MaxInlineBytes = 8);

		await RefusedAsync(() => provider.PutAsync(new S3PutRequestV1(NAME, "data", "a.txt", text, base64))).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PutV1Async_FileOverTheLimitOrOutsideTheRoots_MakesNoCall(bool insideARoot)
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("s3-step-");
		try
		{
			string file = Path.Combine(folder.FullName, "a.bin");
			await File.WriteAllBytesAsync(file, new byte[9], TestContext.Current.CancellationToken).ConfigureAwait(true);
			await using ServiceProvider provider = Services(options =>
			{
				options.MaxFileBytes = insideARoot ? 8 : 64;
				options.AllowedRoots.Add(insideARoot ? folder.FullName : Path.Combine(folder.FullName, "other"));
			});

			await RefusedAsync(() => provider.PutAsync(new S3PutRequestV1(NAME, "data", "a.bin", LocalPath: file))).ConfigureAwait(true);
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Fact]
	public async Task GetV1Async_DestinationOutsideTheRoots_MakesNoCall()
	{
		await using ServiceProvider provider = Services();

		await RefusedAsync(() => provider.GetAsync(new S3GetRequestV1(NAME, "data", "a.txt", Path.Combine(Path.GetTempPath(), "a.txt")))).ConfigureAwait(true);
	}

	[Fact]
	public async Task PutV1Async_StoreWithoutTlsWhileNotAllowed_MakesNoCall()
	{
		await using ServiceProvider provider = Services(static options => options.AllowPlaintext = false);

		await RefusedAsync(() => provider.PutAsync(new S3PutRequestV1(NAME, "data", "a.txt", Text: "x"))).ConfigureAwait(true);
	}

	private ServiceProvider Services(Action<S3StepOptions>? options = null)
		=> S3StepsHost.Services(S3StepsHost.Connection(_store.Url), defaults =>
		{
			defaults.AllowedDestinations.Add("*");
			options?.Invoke(defaults);
		});

	private async Task RefusedAsync(Func<Task> step)
	{
		_ = await Assert.ThrowsAsync<StepFailureException>(step).ConfigureAwait(true);
		Assert.Equal(0, _store.Requests);
	}
}
