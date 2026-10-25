// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of the token of the command activities while their output is parsed: the parser gets the token that the activity timeout cancels, and an activity whose time runs out while one platform is parsed asks no further platform.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerParseCancellationTests
{
	private static CommandResult Result(string command) => new() { Command = command, Output = "raw text", Prompt = "r1#" };

	/// <summary>Verifies that an activity timeout that elapses while the first platform of a <c>cisco_xe</c> device is parsed fails the activity before the fallback platform is asked, for one command and for a batch.</summary>
	/// <param name="batch">Whether the batch activity runs.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CommandActivity_TimedOutWhileAPlatformIsParsed_AsksNoFurtherPlatform(bool batch)
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command)) };
		FakeCliOutputParser parser = new((_, _, _, _) =>
		{
			time.Advance(TimeSpan.FromMinutes(2));
			return new ParseOutcome(ParseStatus.TemplateNotFound, []);
		});
		NetTillerCommandActivities activities = TestHarness.Commands(
			client,
			parser,
			TestHarness.ActivityOptions(static o => o.ActivityTimeout = TimeSpan.FromMinutes(1)),
			TestHarness.CoreOptions(static o => o.DeviceType = "cisco_xe"),
			timeProvider: time);
		Func<Task> send = batch
			? () => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version"]) { Options = DeviceCommandOptions.ParseOutput })
			: () => activities.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput });

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(send).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:TimeoutAfterChange]", failure.Message, StringComparison.Ordinal);
		Assert.Equal("cisco_xe", Assert.Single(parser.Calls).Platform);
		Assert.True(Assert.Single(parser.Tokens).IsCancellationRequested);
	}
}
