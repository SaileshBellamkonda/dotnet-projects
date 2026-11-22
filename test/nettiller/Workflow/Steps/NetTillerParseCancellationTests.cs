// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests of the token of the command steps while their output is parsed: the parser gets it, and a step that is cancelled while one platform is parsed asks no further platform.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerParseCancellationTests
{
	private static CommandResult Result(string command) => new() { Command = command, Output = "raw text", Prompt = "r1#" };

	/// <summary>Verifies that a cancellation of the work item while the first platform of a <c>cisco_xe</c> device is parsed stops the step before the fallback platform is asked, for one command and for a batch.</summary>
	/// <param name="batch">Whether the batch step runs.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CommandStep_CancelledWhileAPlatformIsParsed_AsksNoFurtherPlatform(bool batch)
	{
		// Arrange
		using CancellationTokenSource engine = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command)) };
		FakeCliOutputParser parser = new((_, _, _, _) =>
		{
			engine.Cancel();
			return new ParseOutcome(ParseStatus.TemplateNotFound, []);
		});
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser, coreOptions: TestHarness.CoreOptions(static o => o.DeviceType = "cisco_xe"));
		Func<Task> send = batch
			? () => steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version"]) { Options = DeviceCommandOptions.ParseOutput }, engine.Token)
			: () => steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, engine.Token);

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(send).ConfigureAwait(true);

		// Assert
		Assert.Equal("cisco_xe", Assert.Single(parser.Calls).Platform);
		Assert.True(Assert.Single(parser.Tokens).IsCancellationRequested);
	}
}
