// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.Sdk;

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Hermetic tests of how <see cref="OpsRotaPlusPostgreSqlContainerFixture"/> tells a skip from a failure. The fixture gets its engine probe and its
/// container from the test, so nothing contacts Docker or starts a container.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusPostgreSqlContainerFixtureTests
{
	private const string NO_ENGINE = "No Docker engine is reachable at unix:///nonexistent.";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithoutAnEngine_NoContainerIsBuilt_AndEveryUseSkipsWithTheReason()
	{
		OpsRotaPlusPostgreSqlContainerFixture fixture = new(
			static _ => Task.FromResult(DockerEngineStatus.Unreachable(NO_ENGINE)),
			static () => throw new InvalidOperationException("A container must not be built without an engine."));
		await using (fixture.ConfigureAwait(true))
		{
			await fixture.InitializeAsync().ConfigureAwait(true);

			AssertSkips(() => _ = fixture.DataSource);
			AssertSkips(() => _ = fixture.ConnectionString);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithAnEngine_AContainerThatCannotBeProvidedFails()
	{
		OpsRotaPlusPostgreSqlContainerFixture fixture = new(
			static _ => Task.FromResult(DockerEngineStatus.Available()),
			static () => throw new InvalidOperationException("the container cannot start"));
		await using (fixture.ConfigureAwait(true))
		{
			InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await fixture.InitializeAsync().ConfigureAwait(false)).ConfigureAwait(true);

			Assert.Equal("the container cannot start", error.Message);
		}
	}

	// Record.Exception would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
	private static void AssertSkips(Action use)
	{
		SkipException? skip = null;
		try
		{
			use();
		}
		catch (SkipException ex)
		{
			skip = ex;
		}

		Assert.NotNull(skip);
		Assert.Contains(NO_ENGINE, skip.Message, StringComparison.Ordinal);
	}
}
