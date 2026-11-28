// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.Sdk;

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// Hermetic tests of how <see cref="PostgreSqlFixture"/> tells a skip from a failure. The fixture gets its engine probe and its container from the test, so nothing contacts Docker or
/// starts a container.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlFixtureTests
{
	private const string NO_ENGINE = "No Docker engine is reachable at unix:///nonexistent.";

	/// <summary>Verifies that without an engine no container is built and asking for a database skips the test with the probe's reason.</summary>
	[Fact]
	public async Task CreateDatabaseAsync_WithoutAnEngine_SkipsTheTestWithTheReason()
	{
		PostgreSqlFixture fixture = new(
			static _ => Task.FromResult(DockerEngineStatus.Unreachable(NO_ENGINE)),
			static () => throw new InvalidOperationException("A container must not be built without an engine."));
		await using (fixture.ConfigureAwait(true))
		{
			await fixture.InitializeAsync();

			// Record.ExceptionAsync would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
			SkipException? skip = null;
			try
			{
				_ = await fixture.CreateDatabaseAsync(TestContext.Current.CancellationToken);
			}
			catch (SkipException ex)
			{
				skip = ex;
			}

			Assert.NotNull(skip);
			Assert.Contains(NO_ENGINE, skip.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>Verifies that with an engine that answers, a container that cannot be provided is a failure and not a skip.</summary>
	[Fact]
	public async Task InitializeAsync_WithAnEngineAndNoContainer_Fails()
	{
		PostgreSqlFixture fixture = new(
			static _ => Task.FromResult(DockerEngineStatus.Available()),
			static () => throw new InvalidOperationException("the container cannot start"));
		await using (fixture.ConfigureAwait(true))
		{
			InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await fixture.InitializeAsync());

			Assert.Equal("the container cannot start", error.Message);
		}
	}
}
