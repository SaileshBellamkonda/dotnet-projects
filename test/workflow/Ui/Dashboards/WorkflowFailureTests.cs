// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>A refused or failed read is a state without rows.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class WorkflowFailureTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[Trait("Case", "TC-SOURCE-005")]
	[InlineData(HttpStatusCode.Unauthorized, DataStatus.SignInRequired)]
	[InlineData(HttpStatusCode.Forbidden, DataStatus.Forbidden)]
	[InlineData(HttpStatusCode.NotFound, DataStatus.NotFound)]
	[InlineData(HttpStatusCode.TooManyRequests, DataStatus.Throttled)]
	[InlineData(HttpStatusCode.NotImplemented, DataStatus.Unavailable)]
	[InlineData(HttpStatusCode.ServiceUnavailable, DataStatus.Unavailable)]
	[InlineData(HttpStatusCode.InternalServerError, DataStatus.Failed)]
	[InlineData(HttpStatusCode.BadRequest, DataStatus.Failed)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefusal_IsTheStatusOfTheResult(HttpStatusCode answered, DataStatus expected)
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workers", "{}", answered).Answer("/v1/api/orders", "{}", answered);
		GoldBull.DataSources.IDataSource source = api.CreateSource();

		DataResult result = await source.QueryAsync(Queries.Of("workers"), Token).ConfigureAwait(true);
		DataCatalog catalog = await source.GetCatalogAsync("orders", Token).ConfigureAwait(true);

		Assert.Equal((expected, 0), (result.Status, result.Rows.Count));
		Assert.Equal((expected, 0), (catalog.Status, catalog.Datasets.Count));
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-005")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AThrottledRead_SaysWhenToTryAgain()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workers", "{}", HttpStatusCode.TooManyRequests, retryAfter: "30");

		DataResult result = await api.CreateSource().QueryAsync(Queries.Of("workers"), Token).ConfigureAwait(true);

		Assert.Equal(TimeSpan.FromSeconds(30), result.RetryAfter);
	}

	public static TheoryData<Exception> Unanswered { get; } = new()
	{
		new HttpRequestException("no route"),
		new TaskCanceledException("timeout", new TimeoutException()),
		new TimeoutException(),
	};

	[Theory]
	[Trait("Case", "TC-SOURCE-005")]
	[MemberData(nameof(Unanswered))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnApiThatDoesNotAnswer_IsUnavailable(Exception failure)
	{
		using FakeApi api = new() { Failure = failure };
		GoldBull.DataSources.IDataSource source = api.CreateSource();

		Assert.Equal(DataStatus.Unavailable, (await source.QueryAsync(Queries.Of("workers"), Token).ConfigureAwait(true)).Status);
		Assert.Equal(DataStatus.Unavailable, (await source.GetCatalogAsync("orders", Token).ConfigureAwait(true)).Status);
		Assert.Empty(await source.ListScopesAsync(Token).ConfigureAwait(true));
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-005")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAnswerThatCannotBeRead_IsAFailure()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workers", "<html>");

		Assert.Equal(DataStatus.Failed, (await api.CreateSource().QueryAsync(Queries.Of("workers"), Token).ConfigureAwait(true)).Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCallersCancellation_IsNotAResult()
	{
		using FakeApi api = new();
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(true);

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			async () => await api.CreateSource().QueryAsync(Queries.Of("workers"), cancelled.Token).ConfigureAwait(true)).ConfigureAwait(true);
	}
}
