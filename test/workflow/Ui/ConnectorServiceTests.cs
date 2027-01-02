// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components.Forms;

namespace GoldBull.Workflow.Ui;

/// <summary>Covers what the connector and limit screens read from a document, a file, an entry and a refused call.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorServiceTests
{
	[Theory]
	[InlineData(null, false)]
	[InlineData("", false)]
	[InlineData("a b", false)]
	[InlineData("ok-1_Z", true)]
	public void AName_IsShortAndPlain(string? name, bool expected) => Assert.Equal(expected, ConnectorDocument.IsName(name));

	[Theory]
	[InlineData(64, true)]
	[InlineData(65, false)]
	public void AName_HasAtMost64Characters(int length, bool expected) => Assert.Equal(expected, ConnectorDocument.IsName(new string('a', length)));

	[Theory]
	[InlineData(null, null)]
	[InlineData("   ", null)]
	[InlineData("{", null)]
	[InlineData("[1]", null)]
	[InlineData("{}", null)]
	[InlineData("{\"name\":5}", null)]
	[InlineData("{\"name\":\"not a name\"}", null)]
	[InlineData("{\"name\":\"\\uD800\"}", null)]
	[InlineData("\uFEFF{\"name\":\"crm\"}", "crm")]
	public void TheNameOfADocument_IsReadOnlyWhenItCanNameAConnector(string? document, string? expected)
		=> Assert.Equal(expected, ConnectorDocument.ReadName(document));

	[Theory]
	[InlineData("{}")]
	[InlineData("{\"operations\":[]}")]
	[InlineData("not a document")]
	public void ADocumentWithoutOperations_HasNone(string document) => Assert.Empty(ConnectorDocument.ReadOperations(document));

	[Fact]
	public void Operations_SkipWhatIsNotOne()
	{
		const string DOCUMENT = """{"operations":{"skipped":1,"bare":{"method":5,"label":"A label","input":"text"},"full":{"description":"Says more","label":"ignored","input":{}}}}""";

		IReadOnlyList<ConnectorOperation> operations = ConnectorDocument.ReadOperations(DOCUMENT);

		Assert.Equal(["bare", "full"], operations.Select(static operation => operation.Name));
		Assert.Null(operations[0].Method);
		Assert.Equal("A label", operations[0].Description);
		Assert.Null(operations[0].InputSchema);
		Assert.Equal("Says more", operations[1].Description);
		Assert.Equal("{}", operations[1].InputSchema);
	}

	[Fact]
	public void OnlyAShortDocument_IsEditableOnAServer()
	{
		Assert.True(ConnectorDocument.IsEditable(null));
		Assert.False(ConnectorDocument.IsEditable(new string(' ', ConnectorDocument.MAX_EDITABLE_LENGTH + 1)));
	}

	[Fact]
	public void ADraft_IsGivenOnceToItsOwnHub()
	{
		ConnectorDraft draft = new();
		draft.Keep("one", "{}");

		Assert.Null(draft.Take("two"));
		Assert.Null(draft.Take("one"));
		draft.Keep("one", "{}");
		Assert.Equal("{}", draft.Take("one"));
	}

	[Theory]
	[InlineData(null, null, 1, "")]
	[InlineData(4, null, 1, "")]
	[InlineData(4, 60, 1, "4 per 00:01:00")]
	[InlineData(4, 60, 3, "4 per 00:01:00, burst 3")]
	public void TheRateOfALimit_IsSaidInWords(int? permits, int? seconds, int burst, string expected)
	{
		WorkflowLimitDefinitionModel definition = new()
		{
			Name = "mail",
			RatePermits = permits,
			RatePeriod = seconds is { } value ? TimeSpan.FromSeconds(value) : null,
			Burst = burst,
		};

		Assert.Equal(expected, LimitText.Rate(definition));
	}

	[Theory]
	[InlineData(null, true, null)]
	[InlineData("  ", true, null)]
	[InlineData(" 3 ", true, 3)]
	[InlineData("0", false, null)]
	[InlineData("-1", false, null)]
	[InlineData("three", false, null)]
	public void ACount_IsAWholeNumberFromOne(string? text, bool accepted, int? expected)
	{
		Assert.Equal(accepted, LimitText.TryReadCount(text, out int? count));
		Assert.Equal(expected, count);
	}

	[Theory]
	[InlineData(null, true, null)]
	[InlineData(" ", true, null)]
	[InlineData("00:01:00", true, 60)]
	[InlineData("5", false, null)]
	[InlineData("a minute", false, null)]
	public void APeriod_IsWrittenInFull(string? text, bool accepted, int? seconds)
	{
		Assert.Equal(accepted, LimitText.TryReadPeriod(text, out TimeSpan? period));
		Assert.Equal(seconds, (int?)period?.TotalSeconds);
	}

	[Fact]
	public void AStoredInstant_IsTakenAsUtc()
	{
		Assert.Null(LimitText.Instant(null));
		Assert.Equal(TimeSpan.Zero, LimitText.Instant(new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Unspecified))!.Value.Offset);
	}

	[Fact]
	public async Task AFileWithinTheLimit_IsRead()
	{
		(byte[]? content, string? problem) = await ConnectorFile.ReadAsync(new StubFile("{}"u8.ToArray()), 10, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(problem);
		Assert.Equal("{}"u8.ToArray(), content);
	}

	[Fact]
	public async Task AFileThatCannotBeRead_IsReported()
	{
		(byte[]? content, string? problem) = await ConnectorFile.ReadAsync(new StubFile(null), 10, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(content);
		Assert.Equal("The file could not be read.", problem);
	}

	[Fact]
	public void OnlyUtf8_IsDecoded()
	{
		Assert.Equal("a", ConnectorFile.DecodeUtf8([0xEF, 0xBB, 0xBF, (byte)'a']));
		Assert.Null(ConnectorFile.DecodeUtf8([0xC3, 0x28]));
	}

	[Theory]
	[InlineData("{\"problems\":[\"one\",2,\"two\"]}", 2)]
	[InlineData("{\"problems\":\"one\"}", 0)]
	[InlineData("{}", 0)]
	[InlineData("[\"one\"]", 0)]
	[InlineData("<html>", 0)]
	[InlineData("", 0)]
	public async Task TheProblemsOfARefusal_AreItsTexts(string body, int expected)
	{
		using ApiResponse<string> response = await RefusedAsync(body, "application/json").ConfigureAwait(true);

		Assert.Equal(expected, WorkflowApiCall.ReadProblems(response).Count);
	}

	[Theory]
	[InlineData("{\"detail\":\"Too many.\"}", "application/json", "Could not save (409). Too many.")]
	[InlineData("{\"detail\":\"Too many.\"}", "application/problem+json", "Could not save (409). Too many.")]
	[InlineData("{\"detail\":7}", "application/json", "Could not save (409).")]
	[InlineData("[]", "application/json", "Could not save (409).")]
	[InlineData("<html>", "text/html", "Could not save (409).")]
	public async Task ARefusal_CarriesTheDetailOfTheApi(string body, string contentType, string expected)
	{
		using ApiResponse<string> response = await RefusedAsync(body, contentType).ConfigureAwait(true);

		Assert.Equal(expected, WorkflowApiCall.DescribeRefusal("save", response));
	}

	[Fact]
	public void AThrownFailure_NamesTheStatusWhereTheApiAnswered()
	{
		Assert.Empty(WorkflowApiCall.ReadProblems(null));
		Assert.Equal("Could not save (502).", WorkflowApiCall.DescribeError("save", new HttpRequestException("x", null, HttpStatusCode.BadGateway)));
		Assert.Equal("Could not save: the workflow API could not be reached.", WorkflowApiCall.DescribeError("save", new TimeoutException()));
	}

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, ViewStateKind.SignInRequired)]
	[InlineData(HttpStatusCode.Forbidden, ViewStateKind.Forbidden)]
	[InlineData(HttpStatusCode.NotImplemented, ViewStateKind.FeatureOff)]
	[InlineData(null, ViewStateKind.Error)]
	public void TheStatus_ChoosesTheStateOfTheScreen(HttpStatusCode? status, ViewStateKind expected) => Assert.Equal(expected, WorkflowApiCall.StateOf(status));

	private static async Task<ApiResponse<string>> RefusedAsync(string body, string contentType)
	{
		using HttpRequestMessage request = new(HttpMethod.Post, "http://localhost/unused");
#pragma warning disable CA2000 // The returned ApiResponse owns the response and disposes of it
		HttpResponseMessage response = new(HttpStatusCode.Conflict)
#pragma warning restore CA2000
		{
			RequestMessage = request,
			Content = new StringContent(body, Encoding.UTF8, contentType),
		};
		RefitSettings settings = new();
		ApiException error = await ApiException.Create(request, HttpMethod.Post, response, settings).ConfigureAwait(false);

		return new ApiResponse<string>(response, default, settings, error);
	}

	// A file whose content is null breaks off while it is opened.
	private sealed class StubFile(byte[]? content) : IBrowserFile
	{
		public string Name => "crm.json";

		public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

		public long Size => content?.Length ?? 1;

		public string ContentType => "application/json";

		public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
			=> content is null ? throw new IOException("The upload broke off.") : new MemoryStream(content);
	}
}
