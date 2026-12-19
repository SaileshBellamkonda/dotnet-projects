// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Tokens;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// How any <see cref="IUiSessionPersistence"/> behaves: a class per implementation derives from this one and says how to
/// make it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Base class of public xUnit test classes.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class UiSessionPersistenceContractTests
{
	private const string ISSUER = "https://identity.test";

	/// <summary>Gets the time the clock of every test starts at: in the future of the real clock, which a real cache expires by.</summary>
	protected static DateTimeOffset Start { get; } = new(2035, 3, 4, 5, 6, 7, TimeSpan.Zero);

	/// <summary>Makes the implementation under test.</summary>
	/// <param name="clock">The clock that decides when an entry has expired.</param>
	/// <returns>A new, empty implementation.</returns>
	internal abstract IUiSessionPersistence Create(TimeProvider clock);

	[Fact]
	public async Task ASavedSnapshot_IsLoadedWithEveryField()
	{
		SettableClock clock = new(Start);
		IUiSessionPersistence persistence = Create(clock);
		UiSessionSnapshot saved = Snapshot("a1");

		await persistence.SaveAsync(saved, TestContext.Current.CancellationToken).ConfigureAwait(true);
		UiSessionSnapshot? loaded = await persistence.LoadAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertSame(saved, loaded);
	}

	[Fact]
	public async Task ASnapshotWithoutAnIdentityTokenOrAProviderSession_IsLoadedAsSuch()
	{
		SettableClock clock = new(Start);
		IUiSessionPersistence persistence = Create(clock);
		UiSessionSnapshot saved = Snapshot("a1") with { IdentityToken = null, ProviderIssuer = null, ProviderSessionId = null, RefreshToken = null, AccessTokens = [] };

		await persistence.SaveAsync(saved, TestContext.Current.CancellationToken).ConfigureAwait(true);
		UiSessionSnapshot? loaded = await persistence.LoadAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertSame(saved, loaded);
		Assert.Null(loaded!.IdentityToken);
	}

	[Fact]
	public async Task AnUnknownIdentifier_LoadsAsNull()
	{
		IUiSessionPersistence persistence = Create(new SettableClock(Start));

		Assert.Null(await persistence.LoadAsync("nobody", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task SavingAnIdentifierAgain_ReplacesTheEarlierSnapshot()
	{
		IUiSessionPersistence persistence = Create(new SettableClock(Start));
		UiSessionSnapshot later = Snapshot("a1") with { RefreshToken = "refresh-2", LastUsed = Start.AddMinutes(3), AccessTokens = [] };

		await persistence.SaveAsync(Snapshot("a1"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		await persistence.SaveAsync(later, TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertSame(later, await persistence.LoadAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task AfterARemoval_TheSnapshotIsGone_AndRemovingAnUnknownIdentifierIsNoError()
	{
		IUiSessionPersistence persistence = Create(new SettableClock(Start));
		await persistence.SaveAsync(Snapshot("a1"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		await persistence.RemoveAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true);
		await persistence.RemoveAsync("never-saved", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(await persistence.LoadAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task TheSignInsOfOneProviderSession_AreFound_AndNoOtherOnes()
	{
		IUiSessionPersistence persistence = Create(new SettableClock(Start));
		await persistence.SaveAsync(Snapshot("a1") with { ProviderSessionId = "sid-1" }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await persistence.SaveAsync(Snapshot("a2") with { ProviderSessionId = "sid-1" }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await persistence.SaveAsync(Snapshot("b1") with { ProviderSessionId = "sid-2" }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await persistence.SaveAsync(Snapshot("c1") with { ProviderSessionId = "sid-1", ProviderIssuer = "https://other.test" }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		IReadOnlyList<string> found = await persistence.FindByProviderSessionAsync(ISSUER, "sid-1", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["a1", "a2"], found.Order(StringComparer.Ordinal));
		Assert.Empty(await persistence.FindByProviderSessionAsync(ISSUER, "sid-3", TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(await persistence.FindByProviderSessionAsync("https://third.test", "sid-1", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task ARemovedSignIn_IsNoLongerFound()
	{
		IUiSessionPersistence persistence = Create(new SettableClock(Start));
		await persistence.SaveAsync(Snapshot("a1"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		await persistence.SaveAsync(Snapshot("a2"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		await persistence.RemoveAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["a2"], await persistence.FindByProviderSessionAsync(ISSUER, "sid-1", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task ASnapshotWhoseTimeHasPassed_IsNeitherLoadedNorFound()
	{
		SettableClock clock = new(Start);
		IUiSessionPersistence persistence = Create(clock);
		await persistence.SaveAsync(Snapshot("a1") with { ExpiresAt = Start.AddMinutes(10) }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotNull(await persistence.LoadAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true));

		clock.Advance(TimeSpan.FromMinutes(11));

		Assert.Null(await persistence.LoadAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(await persistence.FindByProviderSessionAsync(ISSUER, "sid-1", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task ASnapshotSavedWithAPastTime_IsNotKept()
	{
		IUiSessionPersistence persistence = Create(new SettableClock(Start));

		await persistence.SaveAsync(Snapshot("a1") with { ExpiresAt = Start.AddSeconds(-1) }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(await persistence.LoadAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(await persistence.FindByProviderSessionAsync(ISSUER, "sid-1", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("a:b")]
	[InlineData("a/b/c")]
	[InlineData("goldbull-ui-session:x")]
	[InlineData("with space and %20 and ü")]
	public async Task AnIdentifierWithUnusualCharacters_RoundTrips(string id)
	{
		IUiSessionPersistence persistence = Create(new SettableClock(Start));
		UiSessionSnapshot saved = Snapshot(id);

		await persistence.SaveAsync(saved, TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertSame(saved, await persistence.LoadAsync(id, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task TwoParallelSavesOfDifferentIdentifiers_BothSurvive()
	{
		IUiSessionPersistence persistence = Create(new SettableClock(Start));

		await Task.WhenAll(
			Task.Run(() => persistence.SaveAsync(Snapshot("p1"), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken),
			Task.Run(() => persistence.SaveAsync(Snapshot("p2"), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.NotNull(await persistence.LoadAsync("p1", TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.NotNull(await persistence.LoadAsync("p2", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	/// <summary>Makes a snapshot with several access tokens that expires in an hour.</summary>
	/// <param name="id">The identifier.</param>
	/// <returns>The snapshot.</returns>
	protected static UiSessionSnapshot Snapshot(string id) => new()
	{
		Id = id,
		Subject = "user-1",
		SignedInAt = Start,
		LastUsed = Start.AddMinutes(1),
		ExpiresAt = Start.AddHours(1),
		ProviderIssuer = ISSUER,
		ProviderSessionId = "sid-1",
		IdentityToken = "identity-token",
		ClientId = "ui",
		RefreshToken = "refresh-token-secret",
		AccessTokens =
		[
			new UiAccessTokenSnapshot(null, null, "access-default", "Bearer", Start.AddMinutes(5), "openid profile"),
			new UiAccessTokenSnapshot("https://api.test/", "orders.read", "access-orders", "Bearer", Start.AddMinutes(6), null),
			new UiAccessTokenSnapshot(null, "reports.read", "access-reports", null, Start.AddMinutes(7), "reports.read"),
		],
	};

	/// <summary>Asserts that two snapshots hold the same, field by field.</summary>
	/// <param name="expected">The snapshot that was saved.</param>
	/// <param name="actual">The snapshot that was loaded.</param>
	protected static void AssertSame(UiSessionSnapshot expected, UiSessionSnapshot? actual)
	{
		ArgumentNullException.ThrowIfNull(expected);
		Assert.NotNull(actual);
		Assert.Equal(expected.Id, actual.Id);
		Assert.Equal(expected.Subject, actual.Subject);
		Assert.Equal(expected.SignedInAt, actual.SignedInAt);
		Assert.Equal(expected.LastUsed, actual.LastUsed);
		Assert.Equal(expected.ExpiresAt, actual.ExpiresAt);
		Assert.Equal(expected.ProviderIssuer, actual.ProviderIssuer);
		Assert.Equal(expected.ProviderSessionId, actual.ProviderSessionId);
		Assert.Equal(expected.IdentityToken, actual.IdentityToken);
		Assert.Equal(expected.ClientId, actual.ClientId);
		Assert.Equal(expected.RefreshToken, actual.RefreshToken);
		Assert.Equal(expected.AccessTokens, actual.AccessTokens);
	}
}
