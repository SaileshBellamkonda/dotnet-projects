// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>
/// What the steps refuse before they call the store: a destination that the options do not list, a key with <c>..</c> or a leading <c>/</c>,
/// content and link lifetimes over the limits, a write link while none is allowed, and a store without TLS while that is not allowed. The
/// fake store counts the requests, so a refusal that came too late shows.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureBlobStepRefusalTests : IDisposable
{
	private const string NAME = AzureBlobStepsHost.NAME;

	private readonly FakeBlobServer _store = new();

	public void Dispose() => _store.Dispose();

	// The destination is {container}/{key}, as AzureBlobStepOptions.AllowedDestinations documents.
	[Theory]
	[InlineData(null, "data", "in/a.txt")]
	[InlineData("data/in/*", "data", "out/a.txt")]
	[InlineData("data/in/a.txt", "data", "in/A.txt")]
	[InlineData("other/*", "data", "in/a.txt")]
	public async Task PutV1Async_DestinationNotAllowed_MakesNoCall(string? allowed, string container, string key)
	{
		await using ServiceProvider provider = Services(options =>
		{
			options.AllowedDestinations.Clear();
			if (allowed is not null)
			{
				options.AllowedDestinations.Add(allowed);
			}
		});

		await RefusedAsync(() => provider.PutAsync(new AzureBlobPutRequestV1(NAME, container, key, Text: "x"))).ConfigureAwait(true);
	}

	// A slash in the container would move text from the key into the container of an allow list entry.
	[Theory]
	[InlineData("data", "")]
	[InlineData("data", "/in/a.txt")]
	[InlineData("data", "in/../secret.txt")]
	[InlineData("data", "..")]
	[InlineData("data/in", "a.txt")]
	[InlineData("", "a.txt")]
	public async Task GetV1Async_KeyOrContainerThatCannotBeUsed_MakesNoCall(string container, string key)
	{
		await using ServiceProvider provider = Services();

		await RefusedAsync(() => provider.GetAsync(new AzureBlobGetRequestV1(NAME, container, key))).ConfigureAwait(true);
	}

	// The client drops such a segment from the address, so that another blob would be reached than the one asked for.
	[Theory]
	[InlineData(".", "a.txt")]
	[InlineData("..", "a.txt")]
	[InlineData("data", "./a.txt")]
	[InlineData("data", "in/./a.txt")]
	[InlineData("data", "in/.")]
	public async Task PutV1Async_NameThatTheAddressWouldDrop_MakesNoCall(string container, string key)
	{
		await using ServiceProvider provider = Services(static options => options.AllowedDestinations.Add("*"));

		await RefusedAsync(() => provider.PutAsync(new AzureBlobPutRequestV1(NAME, container, key, Text: "x"))).ConfigureAwait(true);
	}

	[Fact]
	public async Task DeleteV1Async_KeyWithParentSegment_MakesNoCall()
	{
		await using ServiceProvider provider = Services();

		await RefusedAsync(() => provider.DeleteAsync(new AzureBlobDeleteRequestV1(NAME, "data", "in/../a.txt"))).ConfigureAwait(true);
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

		await RefusedAsync(() => provider.ListAsync(new AzureBlobListRequestV1(NAME, "data", prefix, maxEntries))).ConfigureAwait(true);
	}

	// A list shows every key with its prefix, so only an entry that ends in * can allow it.
	[Fact]
	public async Task ListV1Async_PrefixAllowedByAnExactEntryOnly_MakesNoCall()
	{
		await using ServiceProvider provider = Services(static options =>
		{
			options.AllowedDestinations.Clear();
			options.AllowedDestinations.Add("data/in/a.txt");
		});

		await RefusedAsync(() => provider.ListAsync(new AzureBlobListRequestV1(NAME, "data", "in/a.txt"))).ConfigureAwait(true);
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

		await RefusedAsync(() => provider.SignedLinkAsync(new AzureBlobSignedLinkRequestV1(NAME, "data", "a.txt", write, lifetimeSeconds))).ConfigureAwait(true);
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

		await RefusedAsync(() => provider.PutAsync(new AzureBlobPutRequestV1(NAME, "data", "a.txt", text, base64))).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PutV1Async_FileOverTheLimitOrOutsideTheRoots_MakesNoCall(bool insideARoot)
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("blob-step-");
		try
		{
			string file = Path.Combine(folder.FullName, "a.bin");
			await File.WriteAllBytesAsync(file, new byte[9], TestContext.Current.CancellationToken).ConfigureAwait(true);
			await using ServiceProvider provider = Services(options =>
			{
				options.MaxFileBytes = insideARoot ? 8 : 64;
				options.AllowedRoots.Add(insideARoot ? folder.FullName : Path.Combine(folder.FullName, "other"));
			});

			await RefusedAsync(() => provider.PutAsync(new AzureBlobPutRequestV1(NAME, "data", "a.bin", LocalPath: file))).ConfigureAwait(true);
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

		await RefusedAsync(() => provider.GetAsync(new AzureBlobGetRequestV1(NAME, "data", "a.txt", Path.Combine(Path.GetTempPath(), "a.txt")))).ConfigureAwait(true);
	}

	[Fact]
	public async Task PutV1Async_AccountWithoutTlsWhileNotAllowed_MakesNoCall()
	{
		await using ServiceProvider provider = Services(static options => options.AllowPlaintext = false);

		await RefusedAsync(() => provider.PutAsync(new AzureBlobPutRequestV1(NAME, "data", "a.txt", Text: "x"))).ConfigureAwait(true);
	}

	private ServiceProvider Services(Action<AzureBlobStepOptions>? options = null)
		=> AzureBlobStepsHost.Services(AzureBlobStepsHost.Connection(_store.Url), defaults =>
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
