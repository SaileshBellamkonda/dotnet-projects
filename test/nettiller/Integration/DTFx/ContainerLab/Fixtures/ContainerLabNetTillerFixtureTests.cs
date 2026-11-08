// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http;

using GoldBull.ContainerLab.Testing;

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Hermetic tests of how <see cref="ContainerLabNetTillerFixture"/> tells a skip from a failure: no Docker engine (nothing to run on) is a skip, an engine that answers but a helper container that
/// cannot validate a trivial topology is a failure. The fixture gets its Docker engine probe and its validation from the test, so nothing contacts Docker or starts a container.
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabNetTillerFixtureTests
{
	private static Task<DockerEngineStatus> EngineAvailable(CancellationToken cancellationToken) => Task.FromResult(DockerEngineStatus.Available());

	/// <summary>An engine probe that finds no engine, with the reason that the real probe gives for it (so every test of the skip sees the real hint).</summary>
	private static Task<DockerEngineStatus> NoEngine(CancellationToken cancellationToken) =>
		new DockerEngineProbe(() => "unix:///nonexistent-goldbull.sock", _ => throw new HttpRequestException("Connection failed."), TimeSpan.FromSeconds(5)).ProbeAsync(cancellationToken);

	/// <summary>
	/// Verifies that a machine with no Docker engine is a skip with a reason, not a failure; that the reason names the Testcontainers host setting for WSL; and that no helper container is started.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenNoDockerEngineAnswers_IsUnavailableAndNeverValidates()
	{
		// Arrange
		int validations = 0;
		await using ContainerLabNetTillerFixture fixture = new(NoEngine, _ =>
		{
			validations++;
			return Task.CompletedTask;
		});

		// Act
		ContainerLabNetTillerResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.False(resolution.IsAvailable);
		Assert.False(resolution.IsFailure);
		Assert.Contains("No Docker engine is reachable", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(0, validations);
	}

	/// <summary>
	/// Verifies that a test is skipped, with the engine probe's reason, when no Docker engine answers.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenNoDockerEngineAnswers_SkipsTheTestWithTheReason()
	{
		// Arrange
		await using ContainerLabNetTillerFixture fixture = new(NoEngine, _ => Task.CompletedTask);

		// Act
		// Record.ExceptionAsync would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
		SkipException? skip = null;
		try
		{
			await fixture.RequireAsync();
		}
		catch (SkipException ex)
		{
			skip = ex;
		}

		// Assert
		Assert.NotNull(skip);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", skip.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an engine that answers and a helper container that validates the trivial topology make the tier available, and that a test is then let through.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenTheEngineAnswersAndTheHelperValidates_LetsTheTestRun()
	{
		// Arrange
		await using ContainerLabNetTillerFixture fixture = new(EngineAvailable, _ => Task.CompletedTask);

		// Act
		ContainerLabNetTillerResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
		Exception? outcome = await Record.ExceptionAsync(fixture.RequireAsync);

		// Assert
		Assert.True(resolution.IsAvailable);
		Assert.False(resolution.IsFailure);
		Assert.Null(resolution.Reason);
		Assert.Null(outcome);
	}

	/// <summary>
	/// Verifies that a helper container that cannot validate a trivial topology although the engine answers is a failure, not a skip, whatever it throws (including the
	/// <see cref="ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE"/> the documented mount race ends in), and that the reason names the error and the Testcontainers host setting for WSL.
	/// </summary>
	/// <param name="helperUnavailable">Whether the validation throws the helper-container-unavailable <see cref="ContainerLabException"/> (otherwise an <see cref="InvalidOperationException"/>).</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ResolveAsync_WhenTheEngineAnswersButTheHelperCannotValidate_Fails(bool helperUnavailable)
	{
		// Arrange
		Exception error = helperUnavailable
			? ContainerLabException.Create(ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE, "The helper container could not be started.")
			: new InvalidOperationException("The image cannot be pulled.");
		await using ContainerLabNetTillerFixture fixture = new(EngineAvailable, _ => throw error);

		// Act
		ContainerLabNetTillerResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.False(resolution.IsAvailable);
		Assert.True(resolution.IsFailure);
		Assert.Contains(error.GetType().Name, resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a test fails (and is not skipped) when the engine answers but the helper container is unusable.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenTheEngineAnswersButTheHelperCannotValidate_FailsTheTest()
	{
		// Arrange
		await using ContainerLabNetTillerFixture fixture = new(EngineAvailable, _ => throw new InvalidOperationException("The image cannot be pulled."));

		// Act
		Exception? outcome = await Record.ExceptionAsync(fixture.RequireAsync);

		// Assert
		Assert.IsType<FailException>(outcome);
		Assert.Contains("The image cannot be pulled.", outcome.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the tier is probed once, however often it is asked about: the result is shared by every test of the assembly.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenAskedRepeatedly_ProbesOnce()
	{
		// Arrange
		int engineProbes = 0;
		int validations = 0;
		await using ContainerLabNetTillerFixture fixture = new(
			token =>
			{
				engineProbes++;
				return EngineAvailable(token);
			},
			_ =>
			{
				validations++;
				return Task.CompletedTask;
			});

		// Act
		ContainerLabNetTillerResolution first = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
		ContainerLabNetTillerResolution second = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(first, second);
		Assert.Equal(1, engineProbes);
		Assert.Equal(1, validations);
	}

	/// <summary>
	/// Verifies that the construction rejects missing parts.
	/// </summary>
	[Fact]
	public void Constructor_WithMissingParts_Throws()
	{
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => new ContainerLabNetTillerFixture(null!, _ => Task.CompletedTask));
		Assert.Throws<ArgumentNullException>(() => new ContainerLabNetTillerFixture(EngineAvailable, null!));
	}
}
