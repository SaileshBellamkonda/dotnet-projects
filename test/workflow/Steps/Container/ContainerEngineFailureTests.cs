// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Container;

/// <summary>What the step makes of an engine that fails or answers unexpectedly.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerEngineFailureTests
{
	private static ContainerStepsHost Host(FakeCli cli)
		=> new(
			static options => options.Endpoint = new Uri("tcp://127.0.0.1:2375"),
			engines: new ContainerEngines { Runtime = variables => DockerRuntime.Create(cli, variables) });

	[Fact]
	public async Task ANameThatIsTaken_ByAContainerThatThenWent_FailsForGood()
	{
		FakeCli cli = new() { CreateError = "Error response from daemon: Conflict. The container name is already in use.\n" };
		using ContainerStepsHost host = Host(cli);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.True(failure.FailureDetails?.IsNonRetriable);
		Assert.Contains("was removed while it was awaited", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(cli.Commands, static command => command.Arguments[0] is "start" or "rm");
	}

	[Fact]
	public async Task AContainerThatIsGone_WhenItIsRemoved_IsNotReported()
	{
		FakeCli cli = new() { RemoveError = "Error response from daemon: No such container: 0123abcd\n" };
		using ContainerStepsHost host = Host(cli);

		ContainerRunResultV1 result = await host.RunAsync();

		Assert.Equal(0, result.ExitCode);
		Assert.DoesNotContain("could not be removed", string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
	}

	[Fact]
	public async Task AnAddressThatCannotBeFound_IsReported()
	{
		using ContainerStepsHost host = new(engines: new ContainerEngines { Discover = static () => null });

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Contains("could not be found", failure.Message, StringComparison.Ordinal);
		Assert.NotEqual(true, failure.FailureDetails?.IsNonRetriable);
	}

	// A connection failure that another attempt cannot change stays; the others are tried again
	[Theory]
	[InlineData(ConnectionFailureReason.UnknownConnection, true)]
	[InlineData(ConnectionFailureReason.AddressBlocked, true)]
	[InlineData(ConnectionFailureReason.Unreachable, false)]
	public async Task ASecretThatCannotBeRead_IsRetried_OnlyWhenThatCanHelp(ConnectionFailureReason reason, bool final)
	{
		using ContainerStepsHost host = new();
		host.Engine.OnCreate = new ConnectionException("vault", reason);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Equal("A secret of the image could not be read.", failure.Message);
		Assert.Equal(final, failure.FailureDetails?.IsNonRetriable == true);
	}

	[Fact]
	public async Task AContainerTheEngineCouldNotRemove_AfterRefusingItsLimits_IsLogged()
	{
		using ContainerStepsHost host = new();
		host.Engine.OnCreate = new RuntimeSettingNotSupportedException("docker", new SettingRejection("HostConfig.CapDrop", SupportedByAnotherRuntime: false))
		{
			LeftContainerId = "left-4d2e",
		};

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Contains("HostConfig.CapDrop", failure.Message, StringComparison.Ordinal);
		Assert.Contains("left-4d2e", string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
	}

	[Fact]
	public async Task ALostContainer_ThatCannotBeLookedFor_IsLogged_WithoutItsSecret()
	{
		using ContainerStepsHost host = new();
		host.Engine.AfterCreate = new HttpRequestException("connection reset");
		host.Engine.OnInspectAfterCreate = new DockerApiException(HttpStatusCode.InternalServerError, "gone " + ContainerStepsHost.SECRET);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		string logged = string.Join('\n', host.Log.Entries);
		Assert.Contains("could not be removed", logged, StringComparison.Ordinal);
		Assert.Contains("gb-run-", logged, StringComparison.Ordinal);
		Assert.DoesNotContain(ContainerStepsHost.SECRET, logged, StringComparison.Ordinal);
	}
}
