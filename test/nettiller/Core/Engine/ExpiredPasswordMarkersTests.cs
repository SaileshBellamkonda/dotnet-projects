// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the list of expired-password markers as data: what each pattern is, what it matches, and what it must leave alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExpiredPasswordMarkersTests
{
	private static readonly PatternCache _cache = new();

	private static List<int> MatchingMarkers(string text) =>
		[.. ExpiredPasswordMarkers.Patterns.Select(static (pattern, index) => (pattern, index)).Where(item => _cache.Get(item.pattern.Pattern, item.pattern.Options).IsMatch(text)).Select(static item => item.index)];

	/// <summary>
	/// Verifies that every marker is a refusal that the pattern check accepts, that it is anchored to the end of the text (a device that waits for input has stopped at the question, so a banner followed by a
	/// prompt never matches), and that it does not match the empty text.
	/// </summary>
	[Fact]
	public void Patterns_AreEndAnchoredRefusalsThatTheReadsAccept()
	{
		// Arrange
		IReadOnlyList<ReadPattern> patterns = ExpiredPasswordMarkers.Patterns;

		// Act
		List<string?> problems = [.. patterns.Select(static pattern => PatternCheck.Problem(pattern.Pattern, pattern.Options))];
		List<bool> anchored = [.. patterns.Select(static pattern => PatternCheck.IsEndAnchored(pattern.Pattern))];

		// Assert
		Assert.All(patterns, static pattern => Assert.Equal(ReadPatternRole.Refusal, pattern.Role));
		Assert.All(patterns, static pattern => Assert.True(pattern.Options.HasFlag(RegexOptions.IgnoreCase)));
		Assert.All(problems, Assert.Null);
		Assert.All(anchored, Assert.True);
	}

	/// <summary>
	/// Verifies that every text that ends in a password-change question is matched by the marker that is meant for it and by no other, so that dropping one marker leaves its texts unmatched.
	/// </summary>
	/// <param name="marker">The position of the marker in the list.</param>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(ExpiredPasswordSamples.ByMarker), MemberType = typeof(ExpiredPasswordSamples))]
	public void Patterns_MatchTheQuestionOfAPasswordChange_ByTheMarkerMeantForIt(int marker, string text)
	{
		// Arrange

		// Act
		List<int> matching = MatchingMarkers(text);

		// Assert
		Assert.Equal([marker], matching);
	}

	/// <summary>
	/// Verifies that the samples cover every marker of the list: a marker added without a sample would be untested.
	/// </summary>
	[Fact]
	public void Samples_CoverEveryMarker()
	{
		// Arrange
		HashSet<int> covered = [.. ExpiredPasswordSamples.CoveredMarkers];

		// Act
		HashSet<int> expected = [.. Enumerable.Range(0, ExpiredPasswordMarkers.Patterns.Count)];

		// Assert
		Assert.True(expected.SetEquals(covered));
	}

	/// <summary>
	/// Verifies that the output of an expired account, as a real server printed it (a greeting, the warning, the question of the program that changes the password), is matched.
	/// </summary>
	[Fact]
	public void Patterns_MatchTheOutputOfAnExpiredAccount()
	{
		// Arrange

		// Act
		List<int> matching = MatchingMarkers(ExpiredPasswordSamples.LAB_OUTPUT);

		// Assert
		Assert.NotEmpty(matching);
	}

	/// <summary>
	/// Verifies that text which only talks about a password change is left alone: a banner followed by a prompt, a statement that nothing follows, a heading, a login question and the question of <c>sudo</c>.
	/// </summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(ExpiredPasswordSamples.NotQuestions), MemberType = typeof(ExpiredPasswordSamples))]
	public void Patterns_DoNotMatchTextThatOnlyTalksAboutAPasswordChange(string text)
	{
		// Arrange

		// Act
		List<int> matching = MatchingMarkers(text);

		// Assert
		Assert.Empty(matching);
	}

	/// <summary>
	/// Verifies that the markers do not depend on the case of the device's text.
	/// </summary>
	[Fact]
	public void Patterns_IgnoreTheCaseOfTheText()
	{
		// Arrange

		// Act
		List<int> matching = MatchingMarkers("CURRENT PASSWORD: ");

		// Assert
		Assert.Equal([0], matching);
	}

	/// <summary>
	/// Verifies that only the instances of the list are markers, so that a refusal pattern of a driver with the same text is not taken for one.
	/// </summary>
	[Fact]
	public void IsMarker_IsTrueOnlyForTheInstancesOfTheList()
	{
		// Arrange
		ReadPattern first = ExpiredPasswordMarkers.Patterns[0];
		ReadPattern copy = first with { };
		ReadPattern other = new() { Pattern = "Current password:[ \\t]*\\z", Role = ReadPatternRole.Refusal };

		// Act
		bool isFirst = ExpiredPasswordMarkers.IsMarker(first);
		bool isCopy = ExpiredPasswordMarkers.IsMarker(copy);
		bool isOther = ExpiredPasswordMarkers.IsMarker(other);

		// Assert
		Assert.True(isFirst);
		Assert.False(isCopy);
		Assert.False(isOther);
	}

	/// <summary>
	/// Verifies the exception of a failed open: an authentication failure that is not retriable, that did not change the device and whose message is the fixed text.
	/// </summary>
	[Fact]
	public void Failure_IsANonRetriableAuthenticationFailureWithFixedText()
	{
		// Arrange

		// Act
		DeviceAuthenticationException failure = ExpiredPasswordMarkers.Failure();

		// Assert
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
		Assert.Equal(ExpiredPasswordMarkers.MESSAGE, failure.Message);
		Assert.Null(failure.InnerException);
	}

	/// <summary>
	/// Verifies that the expressions of the markers are built once and shared: two caches that were seeded hand out the very same instances, so a session does not build them again.
	/// </summary>
	[Fact]
	public void Seed_GivesEveryCacheTheSameExpressions()
	{
		// Arrange
		PatternCache first = new();
		PatternCache second = new();

		// Act
		ExpiredPasswordMarkers.Seed(first);
		ExpiredPasswordMarkers.Seed(second);

		// Assert
		Assert.All(ExpiredPasswordMarkers.Patterns, pattern => Assert.Same(first.Get(pattern.Pattern, pattern.Options), second.Get(pattern.Pattern, pattern.Options)));
	}

	/// <summary>
	/// Verifies that a session seeds its cache when its first scanning read runs, and not before: a cache that was never scanned builds its own expression.
	/// </summary>
	[Fact]
	public async Task Read_WhileScanning_SeedsTheCacheOfTheSession()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		transport.Emit("router#");
		PatternCache scanned = new();
		PatternCache untouched = new();
		SessionContext context = new(transport, TestSessions.Options("cisco_ios", time), VendorDescriptors.CiscoIos(), new SecretSet(TestSessions.PASSWORD, null), scanned) { ScansForExpiredPassword = true };
		PatternCache reference = new();
		ExpiredPasswordMarkers.Seed(reference);
		ReadPattern marker = ExpiredPasswordMarkers.Patterns[0];
		ReadSpec spec = new() { Patterns = [new ReadPattern { Pattern = @"router#\s*\z", Role = ReadPatternRole.Prompt }], Timeout = TimeSpan.FromSeconds(5) };

		// Act
		_ = await context.ReadAsync(spec, TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(reference.Get(marker.Pattern, marker.Options), scanned.Get(marker.Pattern, marker.Options));
		Assert.NotSame(reference.Get(marker.Pattern, marker.Options), untouched.Get(marker.Pattern, marker.Options));
	}
}
