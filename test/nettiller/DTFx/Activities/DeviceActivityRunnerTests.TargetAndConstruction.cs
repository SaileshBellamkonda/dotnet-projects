// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

public sealed partial class DeviceActivityRunnerTests
{
	#region Text and target

	/// <summary>
	/// Verifies that the scrubber removes the secrets of the credential domain, and passes null through.
	/// </summary>
	[Fact]
	public void Scrub_RemovesTheSecretsOfTheDomain()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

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
		DeviceActivityRunner runner = Runner();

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
		DeviceActivityRunner runner = Runner(TestHarness.Executor(TestHarness.ActivityOptions(o => o.MaxOutputLength = 8)));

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
		DeviceActivityRunner runner = Runner();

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
	/// Verifies that the target of a request follows the policy of the credential domain on a connection override: it is the override when the host allows it, and the request is refused as <c>Unsupported</c> when it does not.
	/// </summary>
	[Fact]
	public void ResolveTarget_FollowsThePolicyOnAConnectionOverride()
	{
		// Arrange
		DeviceActivityRunner allowing = Runner(TestHarness.Executor(TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = true)));
		DeviceActivityRunner refusing = Runner(TestHarness.Executor(TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false)));
		DeviceConnectionOverrideV2 connection = new("10.9.9.9", null, null);

		// Act
		DeviceTarget allowed = allowing.ResolveTarget(connection);
		DeviceTarget configured = refusing.ResolveTarget(null);
		DurableTaskFailureException refused = Assert.Throws<DurableTaskFailureException>(() => refusing.ResolveTarget(connection));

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
	[InlineData("runner.names", "activityNames")]
	[InlineData("context.client", "client")]
	[InlineData("context.runner", "runner")]
	[InlineData("context.services", "services")]
	[InlineData("shared.services", "services")]
	[InlineData("context.provider", "provider")]
	[InlineData("context.both", "provider")]
	[InlineData("context.names", "activityNames")]
	[InlineData("read.contract", "contract")]
	[InlineData("read.type", "type")]
	[InlineData("builtin.names", "activityNames")]
	[InlineData("registered.services", "services")]
	[InlineData("registered.owner", "owner")]
	[InlineData("registered.names", "names")]
	[InlineData("check.services", "services")]
	[InlineData("check.pack", "pack")]
	[InlineData("check.owner", "owner")]
	[InlineData("check.entries", "entries")]
	public void TheInternalConstructorsAndHelpers_RefuseAMissingArgument(string call, string parameter)
	{
		// Arrange
		NetTillerActivityExecutor executor = TestHarness.Executor();
		DeviceActivityRunner runner = Runner(executor);
		FakeNetTillerClient client = new();
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();

		// Act
		ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() =>
		{
			object? result = call switch
			{
				"runner.executor" => new DeviceActivityRunner(null!, []),
				"runner.names" => new DeviceActivityRunner(executor, null!),
				"context.client" => new DeviceActivityContext(null!, runner, provider, null),
				"context.runner" => new DeviceActivityContext(client, null!, provider, null),
				"context.services" => new DeviceActivityContext(client, runner, null!, null),
				"shared.services" => Void(static () => NetTillerActivityRegistration.AddSharedActivityServices(null!)),
				"context.provider" => NetTillerActivityRegistration.CreateDeviceContext(null!, null, []),
				"context.both" => NetTillerActivityRegistration.CreateDeviceContext(null!, null, null!),
				"context.names" => NetTillerActivityRegistration.CreateDeviceContext(provider, null, null!),
				"read.contract" => ContributedRegistrations.ReadActivities(null!),
				"read.type" => ContributedRegistrations.ReadOrchestration(null!),
				"builtin.names" => Void(static () => ContributedRegistrations.RejectBuiltInOperations(null!)),
				"registered.services" => Void(static () => ContributedRegistrations.RejectRegistered<TaskActivity>(null!, null, "owner", [])),
				"registered.owner" => Void(static () => ContributedRegistrations.RejectRegistered<TaskActivity>(new ServiceCollection(), null, null!, [])),
				"check.services" => ContributedRegistrations.CheckOrchestrations(null!, "Sample", "owner", []),
				"check.pack" => ContributedRegistrations.CheckOrchestrations(new ServiceCollection(), null!, "owner", []),
				"check.owner" => ContributedRegistrations.CheckOrchestrations(new ServiceCollection(), "Sample", null!, []),
				"check.entries" => ContributedRegistrations.CheckOrchestrations(new ServiceCollection(), "Sample", "owner", null!),
				_ => Void(static () => ContributedRegistrations.RejectRegistered<TaskActivity>(new ServiceCollection(), null, "owner", null!)),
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
