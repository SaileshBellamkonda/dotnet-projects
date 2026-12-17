// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using GoldBull.NetTiller.Core.Telemetry;

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class DeviceStepRunnerTests
{
	#region Text and target

	/// <summary>
	/// Verifies that the scrubber removes the secrets of the credential domain, and passes null through.
	/// </summary>
	[Fact]
	public void Scrub_RemovesTheSecretsOfTheDomain()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		string? scrubbed = runner.Scrub($"password {TestHarness.PASSWORD} enable {TestHarness.ENABLE_SECRET}");
		string? none = runner.Scrub(null);

		// Assert
		Assert.NotNull(scrubbed);
		Assert.DoesNotContain(TestHarness.PASSWORD, scrubbed, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.ENABLE_SECRET, scrubbed, StringComparison.Ordinal);
		Assert.StartsWith("password ", scrubbed, StringComparison.Ordinal);
		Assert.Null(none);
	}

	/// <summary>
	/// Verifies that a safe message is one line of printable text without the secrets, with a token of the failure format rewritten, cut at 1,024 characters.
	/// </summary>
	[Fact]
	public void SafeMessage_ReturnsOneScrubbedBoundedLine()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		string line = runner.SafeMessage($"first\nsecond [NT:Timeout] {TestHarness.PASSWORD}");
		string bounded = runner.SafeMessage(new string('y', 5_000));

		// Assert
		Assert.StartsWith("first second [NT.Timeout] ", line, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, line, StringComparison.Ordinal);
		Assert.Equal(1_024, bounded.Length);
	}

	/// <summary>
	/// Verifies that a returned output is cut at the output limit of the credential domain, and that a text within the limit and a missing text are not reported as cut.
	/// </summary>
	[Fact]
	public void BoundOutput_CutsAtTheLimitOfTheDomain()
	{
		// Arrange
		DeviceStepRunner runner = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.MaxOutputLength = 8)));

		// Act
		(string? cut, bool wasCut) = runner.BoundOutput("0123456789");
		(string? whole, bool wholeWasCut) = runner.BoundOutput("01234567");
		(string? none, bool noneWasCut) = runner.BoundOutput(null);

		// Assert
		Assert.Equal("01234567", cut);
		Assert.True(wasCut);
		Assert.Equal("01234567", whole);
		Assert.False(wholeWasCut);
		Assert.Null(none);
		Assert.False(noneWasCut);
	}

	/// <summary>
	/// Verifies that a returned output is scrubbed of the secrets of the credential domain before it is cut, with a limit that is longer than the secret.
	/// </summary>
	[Fact]
	public void BoundOutput_ScrubsTheSecretsOfTheDomain()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		(string? scrubbed, bool wasCut) = runner.BoundOutput($"login {TestHarness.PASSWORD} accepted");

		// Assert
		Assert.NotNull(scrubbed);
		Assert.DoesNotContain(TestHarness.PASSWORD, scrubbed, StringComparison.Ordinal);
		Assert.StartsWith("login ", scrubbed, StringComparison.Ordinal);
		Assert.EndsWith(" accepted", scrubbed, StringComparison.Ordinal);
		Assert.False(wasCut);
	}

	/// <summary>
	/// Verifies that the secrets are removed before the output is cut, and not after: with a limit that falls inside the secret, no part of it may be left, because a cut secret is no longer one that the scrubber can find.
	/// </summary>
	[Fact]
	public void BoundOutput_WhenTheLimitFallsInsideASecret_LeavesNoPartOfIt()
	{
		// Arrange
		DeviceStepRunner runner = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.MaxOutputLength = 9)));

		// Act
		(string? bound, bool wasCut) = runner.BoundOutput($"login {TestHarness.PASSWORD} accepted");

		// Assert
		Assert.DoesNotContain("Sup", bound, StringComparison.Ordinal);
		Assert.Equal("login ***", bound);
		Assert.True(wasCut);
	}

	/// <summary>
	/// Verifies that the target of a request follows the policy of the credential domain on a connection override: it is the override when the host allows it, and the request is refused as <c>Unsupported</c> when it does not.
	/// </summary>
	[Fact]
	public void ResolveTarget_FollowsThePolicyOnAConnectionOverride()
	{
		// Arrange
		DeviceStepRunner allowing = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = true)));
		DeviceStepRunner refusing = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false)));
		DeviceConnectionOverrideV2 connection = new("10.9.9.9", null, null);

		// Act
		DeviceTarget allowed = allowing.ResolveTarget(connection);
		DeviceTarget configured = refusing.ResolveTarget(null);
		StepFailureException refused = Assert.Throws<StepFailureException>(() => refusing.ResolveTarget(connection));

		// Assert
		Assert.Equal("10.9.9.9", allowed.Host);
		Assert.Equal(TestHarness.HOST, configured.Host);
		Assert.StartsWith("[NT:Unsupported]", refused.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Construction

	/// <summary>
	/// Verifies that the runner, the context and the registration helpers refuse a missing argument, and name it.
	/// </summary>
	/// <param name="call">The call that gets the missing argument.</param>
	/// <param name="parameter">The name of the parameter that the exception names.</param>
	[Theory]
	[InlineData("runner.executor", "executor")]
	[InlineData("runner.names", "stepNames")]
	[InlineData("context.client", "client")]
	[InlineData("context.runner", "runner")]
	[InlineData("context.services", "services")]
	[InlineData("context.provider", "provider")]
	[InlineData("context.both", "provider")]
	[InlineData("context.names", "stepNames")]
	[InlineData("builtin.names", "stepNames")]
	[InlineData("read.type", "type")]
	[InlineData("check.services", "services")]
	[InlineData("check.scope", "scope")]
	[InlineData("check.pack", "pack")]
	[InlineData("check.owner", "owner")]
	[InlineData("check.entries", "entries")]
	public void TheInternalConstructorsAndHelpers_RefuseAMissingArgument(string call, string parameter)
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		DeviceStepRunner runner = Runner(executor);
		FakeNetTillerClient client = new();
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() =>
		{
			object? result = call switch
			{
				"runner.executor" => new DeviceStepRunner(null!, []),
				"runner.names" => new DeviceStepRunner(executor, null!),
				"context.client" => new DeviceStepContext(null!, runner, provider, null),
				"context.runner" => new DeviceStepContext(client, null!, provider, null),
				"context.services" => new DeviceStepContext(client, runner, null!, null),
				"context.provider" => NetTillerStepRegistration.CreateDeviceContext(null!, null, []),
				"context.both" => NetTillerStepRegistration.CreateDeviceContext(null!, null, null!),
				"context.names" => NetTillerStepRegistration.CreateDeviceContext(provider, null, null!),
				"builtin.names" => Void(static () => ContributedRegistrations.RejectBuiltInOperations(null!)),
				"read.type" => ContributedRegistrations.ReadWorkflow(null!),
				"check.services" => ContributedRegistrations.CheckWorkflows(null!, builder, "Sample", "owner", []),
				"check.scope" => ContributedRegistrations.CheckWorkflows(new ServiceCollection(), null!, "Sample", "owner", []),
				"check.pack" => ContributedRegistrations.CheckWorkflows(new ServiceCollection(), builder, null!, "owner", []),
				"check.owner" => ContributedRegistrations.CheckWorkflows(new ServiceCollection(), builder, "Sample", null!, []),
				_ => ContributedRegistrations.CheckWorkflows(new ServiceCollection(), builder, "Sample", "owner", null!),
			};
			GC.KeepAlive(result);
		});

		// Assert
		Assert.Equal(parameter, thrown.ParamName);
	}

	private static object? Void(Action action)
	{
		action();
		return null;
	}

	#endregion
}
