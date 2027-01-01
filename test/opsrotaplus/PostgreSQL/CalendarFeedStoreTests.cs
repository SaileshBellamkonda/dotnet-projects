// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves how calendar feeds are kept, found and revoked. The expectations come from the XML documentation of
/// <see cref="IOpsRotaPlusCalendarFeedStore"/>: only the hash of a token is stored, and a revoked feed is not found by it.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CalendarFeedStoreTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Theory]
	[InlineData(CalendarFeedSubjectKind.User)]
	[InlineData(CalendarFeedSubjectKind.Group)]
	public async Task CreateAsync_KeepsTheFeedUnderTheHashOfItsToken(CalendarFeedSubjectKind subjectKind)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusCalendarFeedStore feeds = Feeds();
		byte[] hash = NewHash();
		Guid subjectId = Guid.NewGuid();
		Guid id;
		using (OpsRotaPlusAuditActor.Begin("feed-owner"))
		{
			id = await feeds.CreateAsync(Request(hash, subjectKind, subjectId), cancellationToken).ConfigureAwait(true);
		}

		CalendarFeed? found = await feeds.FindByHashAsync(hash, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(found);
		Assert.Equal(id, found.Id);
		Assert.Equal(subjectKind, found.SubjectKind);
		Assert.Equal(subjectId, found.SubjectId);
		Assert.Equal("feed-owner", found.CreatedBy);
		Assert.Null(found.RevokedAt);
		Assert.Null(await feeds.FindByHashAsync(NewHash(), cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task RevokeAsync_EndsTheLookupAndKeepsTheFeed()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusCalendarFeedStore feeds = Feeds();
		byte[] hash = NewHash();
		Guid id = await feeds.CreateAsync(Request(hash, CalendarFeedSubjectKind.User, Guid.NewGuid()), cancellationToken).ConfigureAwait(true);

		bool revoked = await feeds.RevokeAsync(id, cancellationToken).ConfigureAwait(true);
		bool again = await feeds.RevokeAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.True(revoked);
		Assert.False(again);
		Assert.Null(await feeds.FindByHashAsync(hash, cancellationToken).ConfigureAwait(true));
		Assert.NotNull((await feeds.GetAsync(id, cancellationToken).ConfigureAwait(true))?.RevokedAt);
	}

	[Fact]
	public async Task ListAsync_ForACreator_GivesOnlyTheirFeedsNewestFirst()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusCalendarFeedStore feeds = Feeds();
		string creator = $"creator-{Guid.NewGuid():N}";
		Guid older;
		Guid newer;
		using (OpsRotaPlusAuditActor.Begin(creator))
		{
			older = await feeds.CreateAsync(Request(NewHash(), CalendarFeedSubjectKind.User, Guid.NewGuid()), cancellationToken).ConfigureAwait(true);
			newer = await feeds.CreateAsync(Request(NewHash(), CalendarFeedSubjectKind.Group, Guid.NewGuid()), cancellationToken).ConfigureAwait(true);
		}

		Guid foreign = await feeds.CreateAsync(Request(NewHash(), CalendarFeedSubjectKind.User, Guid.NewGuid()), cancellationToken).ConfigureAwait(true);

		IReadOnlyList<CalendarFeed> own = await feeds.ListAsync(creator, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<CalendarFeed> all = await feeds.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(true);

		Assert.Equal([newer, older], own.Select(static feed => feed.Id));
		Assert.Contains(all, feed => feed.Id == foreign);
	}

	[Fact]
	public async Task CreateAsync_WithSomethingThatIsNotAHash_IsRefused()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusCalendarFeedStore feeds = Feeds();

		_ = await Assert.ThrowsAsync<ArgumentException>(
			() => feeds.CreateAsync(Request(new byte[16], CalendarFeedSubjectKind.User, Guid.NewGuid()), cancellationToken)).ConfigureAwait(true);
		_ = await Assert.ThrowsAsync<ArgumentException>(
			() => feeds.FindByHashAsync(new byte[33], cancellationToken)).ConfigureAwait(true);
	}

	private OpsRotaPlusCalendarFeedStore Feeds() => new(fixture.DataSource);

	private static byte[] NewHash() => RandomNumberGenerator.GetBytes(IOpsRotaPlusCalendarFeedStore.TokenHashLength);

	private static CalendarFeedCreateRequest Request(byte[] hash, CalendarFeedSubjectKind subjectKind, Guid subjectId)
		=> new() { TokenHash = hash, SubjectKind = subjectKind, SubjectId = subjectId };
}
