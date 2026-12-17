// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http;

using DotNet.Testcontainers.Containers;

using Xunit.Sdk;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Integration.NetTiller.Standalone;

public sealed partial class SshTargetFixtureTests
{
	#region Container tier

	/// <summary>
	/// Verifies that a container that starts, prints its host key fingerprint and answers a pinned connection is served as the target, with the login the fixture gave it, and that the
	/// fixture keeps it until it is disposed itself.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheContainerStartsAndAnswers_ServesItAndDisposesItWithTheFixture()
	{
		// Arrange
		await using FakeOpenSshContainer container = new();
		SshTarget? probed = null;
		SshTargetFixture fixture = ContainerFixture(container, (target, _) =>
		{
			probed = target;
			return Task.FromResult(Answer(target));
		});

		SshTargetResolution resolution;
		bool disposedWhileServing;
		try
		{
			// Act
			resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
			disposedWhileServing = container.Disposed;
		}
		finally
		{
			await fixture.DisposeAsync();
		}

		// Assert
		SshTarget target = Assert.IsType<SshTarget>(resolution.Target);
		Assert.Equal(SshTargetSource.Container, target.Source);
		Assert.Equal("127.0.0.1", target.Host);
		Assert.Equal(FakeOpenSshContainer.PUBLISHED_PORT, target.Port);
		Assert.Equal(new string('A', 43), target.HostKeyFingerprintSha256);
		Assert.True(target.WritesAllowed);
		Assert.Equal(target, probed);
		Assert.True(container.Started);
		Assert.Equal(["ssh-keygen -lf /config/ssh_host_keys/ssh_host_ed25519_key.pub"], container.Commands);
		Assert.False(disposedWhileServing);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that a container that cannot be started although the Docker engine answers is a failure, not a skip, whichever step reports it: the container is refused when it is created, or an
	/// image that cannot be pulled or an unreachable resource reaper stops it when it is started. The reason says the engine answered, names the Testcontainers host setting for WSL and
	/// the bring-your-own variables, and the container that was created is disposed.
	/// </summary>
	/// <param name="failAtCreation">Whether creating the container fails (otherwise starting it does).</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ResolveAsync_WhenTheEngineAnswersButTheContainerCannotBeStarted_FailsNotSkips(bool failAtCreation)
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnStart = _ => throw new InvalidOperationException("Initialization has been cancelled.") };
		await using SshTargetFixture fixture = failAtCreation
			? new(_ => null, (target, _) => Task.FromResult(Answer(target)), EngineAvailable, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(1), (_, _, _) => throw new ArgumentException("Initialization has been cancelled."))
			: ContainerFixture(container);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("No OpenSSH container could be started although the Docker engine is reachable", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("Initialization has been cancelled", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("NETTILLER_IT_HOST", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(!failAtCreation, container.Disposed);
	}

	/// <summary>
	/// Verifies that a test that needs the server fails (and is not skipped) when the engine answers but the container cannot be started.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenTheEngineAnswersButTheContainerCannotBeStarted_FailsTheTest()
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnStart = _ => throw new InvalidOperationException("Initialization has been cancelled.") };
		await using SshTargetFixture fixture = ContainerFixture(container);

		// Act
		Exception? outcome = await Record.ExceptionAsync(() => fixture.RequireAsync());

		// Assert
		Assert.IsType<FailException>(outcome);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", outcome.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a start that is cancelled by the fixture's own time limit is a failure too (the engine answered), with the reason saying it timed out.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheContainerStartTimesOut_FailsNotSkips()
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnStart = _ => throw new OperationCanceledException() };
		await using SshTargetFixture fixture = ContainerFixture(container);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("timed out", resolution.Reason, StringComparison.Ordinal);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that a container that started but did not print a host key fingerprint is a failure, not a skip: the tier is there and something in it is wrong. The container is
	/// disposed and no connection is tried.
	/// </summary>
	/// <param name="exitCode">The exit code of <c>ssh-keygen</c>.</param>
	/// <param name="stdout">What it printed.</param>
	[Theory]
	[InlineData(1, "")]
	[InlineData(0, "")]
	[InlineData(0, "the host key file has no fingerprint")]
	public async Task ResolveAsync_WhenTheFingerprintCannotBeRead_FailsAndDisposesTheContainer(int exitCode, string stdout)
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnExec = _ => new ExecResult(stdout, "ssh-keygen: no such file", exitCode) };
		int attempts = 0;
		await using SshTargetFixture fixture = ContainerFixture(container, (target, _) =>
		{
			attempts++;
			return Task.FromResult(Answer(target));
		});

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("did not print a SHA256 fingerprint", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains($"exit code {exitCode}", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(0, attempts);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that a container that started but cannot be reached with its own key is a failure, and that the reason names what the connection reported: a rejected host key or login
	/// ends the wait after one attempt, a container that never answers ends it when the time is up (a step timeout of zero is up after the first attempt, so no test waits).
	/// </summary>
	/// <param name="errorKind">The kind of error the probe reports.</param>
	[Theory]
	[InlineData(nameof(DeviceHostKeyException))]
	[InlineData(nameof(DeviceAuthenticationException))]
	[InlineData(nameof(DeviceConnectionException))]
	public async Task ResolveAsync_WhenTheContainerStartedButCannotBeReached_FailsAndDisposesTheContainer(string errorKind)
	{
		// Arrange
		await using FakeOpenSshContainer container = new();
		int attempts = 0;
		bool rejected = errorKind != nameof(DeviceConnectionException);
		await using SshTargetFixture fixture = ContainerFixture(
			container,
			(target, _) =>
			{
				attempts++;
				return Task.FromResult(Refusal(target, errorKind));
			},
			stepTimeout: rejected ? null : TimeSpan.Zero);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("started, but a pinned connection to it failed", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains(errorKind, resolution.Reason, StringComparison.Ordinal);
		Assert.Contains(rejected ? "The connection failed." : "no answer within", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(1, attempts);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that an unexpected error while the started container is prepared (here: running <c>ssh-keygen</c> inside it) is a failure, not a skip, and does not leak the container.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenPreparingTheStartedContainerThrows_FailsInsteadOfSkipping()
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnExec = _ => throw new InvalidOperationException("The exec endpoint is gone.") };
		await using SshTargetFixture fixture = ContainerFixture(container);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("could not be prepared for the tests", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("InvalidOperationException", resolution.Reason, StringComparison.Ordinal);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that an image setting that is not a container image reference is a failure that names the setting, and that it is reported before any container is created: it is a
	/// mistake in the developer's setup, which a skip would hide (the bug this guards against reported it as a Docker tier that cannot be provided).
	/// </summary>
	/// <param name="image">The value of <c>NETTILLER_IT_OPENSSH_IMAGE</c>.</param>
	[Theory]
	[InlineData("not a valid image!!")]
	[InlineData("UPPER/Case:tag")]
	[InlineData("a b")]
	[InlineData("openssh:")]
	[InlineData("registry.example/openssh@sha256:zz")]
	public async Task ResolveAsync_WithAnImageThatIsNotAnImageReference_FailsWithoutCreatingAContainer(string image)
	{
		// Arrange
		await using FakeOpenSshContainer container = new();
		List<string> images = [];
		CountingEngine engine = new(NoEngine);
		await using SshTargetFixture fixture = ContainerFixture(container, environment: new(StringComparer.Ordinal) { ["NETTILLER_IT_OPENSSH_IMAGE"] = image }, images: images, engine: engine.AskAsync);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("NETTILLER_IT_OPENSSH_IMAGE", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains(image, resolution.Reason, StringComparison.Ordinal);
		Assert.Empty(images);
		Assert.False(container.Started);
		Assert.Equal(0, engine.Calls);
	}

	/// <summary>
	/// Verifies that a valid image setting is the image of the container (trimmed), and that a blank one means the default image, like an unset one: a blank setting is not a mistake.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithAnImageSetting_UsesItAndTreatsABlankOneAsUnset()
	{
		// Arrange
		async Task<string> ImageUsedAsync(string? setting)
		{
			List<string> images = [];
			await using FakeOpenSshContainer container = new();
			await using SshTargetFixture fixture = ContainerFixture(container, environment: new(StringComparer.Ordinal) { ["NETTILLER_IT_OPENSSH_IMAGE"] = setting }, images: images);
			SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
			Assert.NotNull(resolution.Target);
			return Assert.Single(images);
		}

		// Act
		string unset = await ImageUsedAsync(null);
		string blank = await ImageUsedAsync("  ");
		string custom = await ImageUsedAsync(" registry.example/team/openssh-server:1.2.3 ");

		// Assert
		Assert.False(string.IsNullOrWhiteSpace(unset));
		Assert.Equal(unset, blank);
		Assert.Equal("registry.example/team/openssh-server:1.2.3", custom);
	}

	/// <summary>
	/// Verifies that a bring-your-own host makes the container tier unnecessary: no container is created, and Docker is not asked, when the host is set.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithABringYourOwnHost_NeverCreatesAContainer()
	{
		// Arrange
		List<string> images = [];
		await using FakeOpenSshContainer container = new();
		CountingEngine engine = new(EngineAvailable);
		await using SshTargetFixture fixture = ContainerFixture(container, environment: ByoEnvironment(), images: images, engine: engine.AskAsync);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(SshTargetSource.BringYourOwn, resolution.Target?.Source);
		Assert.Empty(images);
		Assert.Equal(0, engine.Calls);
	}

	#endregion
}
