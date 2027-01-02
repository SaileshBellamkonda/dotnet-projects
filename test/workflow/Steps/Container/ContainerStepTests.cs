// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Container;

/// <summary>The step against an engine in memory.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerStepTests
{
	[Fact]
	public async Task ARun_IsLimited_AndIsolated()
	{
		using ContainerStepsHost host = new();
		host.Engine.ExitCode = 3;

		ContainerRunResultV1 result = await host.RunAsync(ContainerStepsHost.Request() with
		{
			Command = ["sh", "-c", "echo $X"],
			Environment = new Dictionary<string, string> { ["X"] = "y" },
		});

		Assert.Equal((3L, "done\n", false), (result.ExitCode, result.Logs, result.Truncated));
		CreateContainerParameters sent = Assert.Single(host.Engine.Created);
		Assert.Equal(ContainerStepsHost.IMAGE, sent.Image);
		Assert.Equal(["sh", "-c", "echo $X"], sent.Cmd);
		Assert.Equal(["X=y", "API_TOKEN=" + ContainerStepsHost.SECRET], sent.Env);
		Assert.Null(sent.Entrypoint);
		Assert.True(string.IsNullOrEmpty(sent.User));
		HostConfig config = sent.HostConfig!;
		Assert.False(config.Privileged);
		Assert.Equal(["ALL"], config.CapDrop);
		Assert.Null(config.CapAdd);
		Assert.Equal(["no-new-privileges"], config.SecurityOpt);
		Assert.Equal("none", Assert.Single(sent.NetworkingConfig.EndpointsConfig!).Key);
		Assert.Null(config.Binds);
		Assert.Null(config.Mounts);
		Assert.True(string.IsNullOrEmpty(config.PidMode));
		Assert.Null(config.PortBindings);
		Assert.Null(sent.ExposedPorts);
		Assert.Equal((512L * 1024 * 1024, 512L * 1024 * 1024, 1_000_000_000L, 256L), (config.Memory, config.MemorySwap, config.NanoCPUs, config.PidsLimit!.Value));
		Assert.Equal("remove", host.Engine.Calls[^1]);
		Assert.Empty(host.Engine.Containers);
	}

	[Fact]
	public async Task TheNetwork_IsThere_OnlyWhenTheHostSaysSo()
	{
		using ContainerStepsHost host = new(static options => options.AllowNetwork = true);

		_ = await host.RunAsync();

		Assert.Equal("bridge", Assert.Single(Assert.Single(host.Engine.Created).NetworkingConfig.EndpointsConfig!).Key);
	}

	[Theory]
	[InlineData("running")]
	[InlineData("exited")]
	[InlineData("created")]
	public async Task AContainerOfTheSameRun_IsAwaited_NotCreatedAgain(string status)
	{
		using ContainerStepsHost host = new();
		host.Engine.OnRemove = new InvalidOperationException("kept for the test");
		_ = await host.RunAsync();
		string name = Assert.Single(host.Engine.Containers.Keys);
		host.Engine.Containers[name] = (host.Engine.Containers[name].Parameters, status);
		host.Engine.Calls.Clear();

		ContainerRunResultV1 result = await host.RunAsync();

		Assert.Equal("done\n", result.Logs);
		Assert.DoesNotContain("create", host.Engine.Calls);
		Assert.Equal(status == "created", host.Engine.Calls.Contains("start"));
	}

	[Theory]
	[InlineData("command")]
	[InlineData("environment")]
	[InlineData("secret")]
	public async Task AKeyWithAnotherRequest_Fails_AndGivesNoLogs(string change)
	{
		using ContainerStepsHost host = new();
		host.Engine.OnRemove = new InvalidOperationException("kept for the test");
		_ = await host.RunAsync();
		host.Engine.Calls.Clear();
		using ContainerStepsHost other = new(
			options => options.AllowedImages[0].SecretEnvironment[change == "secret" ? "SECOND" : "API_TOKEN"] = "secret:config:Keys:Token", shared: host.Engine);
		ContainerRunRequestV1 request = change switch
		{
			"command" => ContainerStepsHost.Request() with { Command = ["id"] },
			"environment" => ContainerStepsHost.Request() with { Environment = new Dictionary<string, string> { ["A"] = "b" } },
			_ => ContainerStepsHost.Request(),
		};

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => other.RunAsync(request));

		Assert.Contains("another", failure.Message, StringComparison.Ordinal);
		Assert.Equal(["inspect"], host.Engine.Calls);
		Assert.Single(host.Engine.Containers);
	}

	[Fact]
	public async Task ARunThatTakesTooLong_Fails_AndIsRemoved()
	{
		using ContainerStepsHost host = new();
		host.Engine.OnWait = static token => Task.Delay(Timeout.Infinite, token);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.RunAsync(ContainerStepsHost.Request() with { Timeout = TimeSpan.FromMilliseconds(50) }));

		Assert.Contains("did not end", failure.Message, StringComparison.Ordinal);
		Assert.Empty(host.Engine.Containers);
	}

	[Fact]
	public async Task ACancelledRun_IsRemoved()
	{
		using ContainerStepsHost host = new();
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		host.Engine.OnWait = async token =>
		{
			await stop.CancelAsync().ConfigureAwait(false);
			token.ThrowIfCancellationRequested();
		};

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.RunAsync(token: stop.Token));

		Assert.Empty(host.Engine.Containers);
	}

	[Fact]
	public async Task LongLogs_KeepTheirEnd_AndAreMarked()
	{
		using ContainerStepsHost host = new(static options => options.MaxLogLength = 10);
		host.Engine.Logs = new string('a', 500) + "0123456789";

		ContainerRunResultV1 result = await host.RunAsync();

		Assert.Equal(("0123456789", true), (result.Logs, result.Truncated));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(3)]
	[InlineData(40)]
	public async Task ASecretInTheLogs_NeverComesBack_HoweverTheyAreCut(int after)
	{
		using ContainerStepsHost host = new(static options => options.MaxLogLength = 20);
		for (int before = 0; before < 90; before++)
		{
			host.Engine.Logs = new string('a', before) + ContainerStepsHost.SECRET + new string('b', after);

			ContainerRunResultV1 result = await host.RunAsync();

			Assert.DoesNotContain(ContainerStepsHost.SECRET[^5..], result.Logs, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task OmittedOutput_IsNotRead()
	{
		using ContainerStepsHost host = new();

		ContainerRunResultV1 result = await host.RunAsync(ContainerStepsHost.Request() with { OmitOutput = true });

		Assert.Empty(result.Logs);
		Assert.DoesNotContain("logs", host.Engine.Calls);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AnEngineThatRepeatsASecret_ShowsItNowhere(bool missingImage)
	{
		using ContainerStepsHost host = new();
		host.Engine.OnCreate = missingImage
			? new DockerImageNotFoundException(HttpStatusCode.NotFound, "no image for " + ContainerStepsHost.SECRET)
			: new DockerApiException(HttpStatusCode.BadRequest, "bad env API_TOKEN=" + ContainerStepsHost.SECRET);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.DoesNotContain(ContainerStepsHost.SECRET, failure + string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.Contains(missingImage ? "not on the engine" : "[redacted]", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARemovalThatFails_IsLogged_AndTheResultStays()
	{
		using ContainerStepsHost host = new();
		host.Engine.OnRemove = new DockerApiException(HttpStatusCode.InternalServerError, "busy " + ContainerStepsHost.SECRET);

		Assert.Equal(0, (await host.RunAsync()).ExitCode);

		string logged = string.Join('\n', host.Log.Entries);
		Assert.Contains("could not be removed", logged, StringComparison.Ordinal);
		Assert.DoesNotContain(ContainerStepsHost.SECRET, logged, StringComparison.Ordinal);
	}

	// Leaves the container of a run behind, as a worker that stops after its creation does
	private static async Task<string> LeaveAsync(ContainerStepsHost host)
	{
		host.Engine.OnRemove = new InvalidOperationException("kept for the test");
		_ = await host.RunAsync().ConfigureAwait(false);
		host.Engine.OnRemove = null;
		host.Engine.Calls.Clear();
		return Assert.Single(host.Engine.Containers.Keys);
	}

	[Fact]
	public async Task AJoinedContainer_HasItsOwnSecretsTakenOut()
	{
		using ContainerStepsHost host = new();
		_ = await LeaveAsync(host);
		using ContainerStepsHost rotated = new(shared: host.Engine, secret: "n3w-55b0e1d7aa");
		host.Engine.Logs = $"old {ContainerStepsHost.SECRET} new n3w-55b0e1d7aa";

		ContainerRunResultV1 result = await rotated.RunAsync();

		Assert.Equal("old [redacted] new [redacted]", result.Logs);
	}

	[Fact]
	public async Task AJoinedContainer_WhoseSecretsCannotBeSeen_IsRefused_AndLeft()
	{
		using ContainerStepsHost host = new();
		_ = await LeaveAsync(host);
		host.Engine.HidesEnvironment = true;

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Equal(["inspect"], host.Engine.Calls);
		Assert.Single(host.Engine.Containers);
	}

	[Fact]
	public async Task AnotherInstance_WithTheSameKey_HasAContainerOfItsOwn()
	{
		using ContainerStepsHost host = new();
		_ = await LeaveAsync(host);

		_ = await host.RunAsync(instance: "other");

		Assert.Contains("create", host.Engine.Calls);
		Assert.Single(host.Engine.Containers);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AJoiner_ThatTimesOutOrIsCancelled_LeavesTheContainer(bool cancel)
	{
		using ContainerStepsHost host = new();
		_ = await LeaveAsync(host);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		host.Engine.OnWait = async token =>
		{
			if (cancel)
			{
				await stop.CancelAsync().ConfigureAwait(false);
			}

			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
		};
		ContainerRunRequestV1 request = ContainerStepsHost.Request() with { Timeout = cancel ? null : TimeSpan.FromMilliseconds(50) };

		Exception? failure = await Record.ExceptionAsync(() => host.RunAsync(request, stop.Token));

		if (cancel)
		{
			_ = Assert.IsType<OperationCanceledException>(failure, exactMatch: false);
		}
		else
		{
			Assert.Contains("did not end", Assert.IsType<StepFailureException>(failure).Message, StringComparison.Ordinal);
		}

		Assert.DoesNotContain("remove", host.Engine.Calls);
		Assert.Single(host.Engine.Containers);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AContainerThatWentWhileItWasAwaited_FailsForGood(bool joined)
	{
		using ContainerStepsHost host = new();
		if (joined)
		{
			_ = await LeaveAsync(host);
		}

		host.Engine.OnWait = _ =>
		{
			host.Engine.Containers.Clear();
			return Task.CompletedTask;
		};

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.True(failure.FailureDetails!.IsNonRetriable);
		Assert.Single(host.Engine.Created, _ => true);
	}

	[Fact]
	public async Task ACreationWhoseAnswerIsLost_LeavesNoContainer()
	{
		using ContainerStepsHost host = new();
		host.Engine.AfterCreate = new HttpRequestException("connection reset");

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Empty(host.Engine.Containers);
	}

	[Fact]
	public async Task AFailedCreation_DoesNotRemoveTheContainerOfAnotherAttempt()
	{
		using ContainerStepsHost host = new();
		string name = await LeaveAsync(host);
		(CreateContainerParameters Parameters, string Status) other = host.Engine.Containers[name];
		host.Engine.Containers.Clear();
		host.Engine.OnCreate = new HttpRequestException("connection reset");
		host.Engine.OnInspectMissing = () => host.Engine.Containers[name] = other;

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Single(host.Engine.Containers);
	}

	[Fact]
	public async Task LogsThatTheEngineCanHaveRotatedAway_AreMarked_AndTrimmed()
	{
		using ContainerStepsHost host = new(static options => options.MaxLogLength = 4_000_000);
		// The rest of a secret whose start went with the older file
		host.Engine.Logs = ContainerStepsHost.SECRET[4..] + "\n" + string.Concat(Enumerable.Repeat("x\n", 200_000));

		ContainerRunResultV1 result = await host.RunAsync();

		Assert.True(result.Truncated);
		Assert.DoesNotContain(ContainerStepsHost.SECRET[4..], result.Logs, StringComparison.Ordinal);
	}
}
