// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core;
using GoldBull.NetTiller.Core.Exceptions;
using GoldBull.NetTiller.Core.Sessions;
using GoldBull.NetTiller.Testing;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Drivers.Huawei.Tests;

/// <summary>Tests the setup, retrieval, views, save and commit of the two Huawei platforms through a session.</summary>
public sealed class HuaweiPlatformSpecTests
{
	private const string PAGING = "screen-length 0 temporary";

	[Fact]
	public async Task ConnectAsyncRejectedPagingCommandStillOpens()
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time).Command(PAGING, "Error: Unrecognized command found at '^' position.");

		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, time);

		Assert.Contains(PAGING + "\n", transport.Writes);
	}

	[Fact]
	public async Task ConnectAsyncSilentPagingCommandFailsWithinThePreparationTime()
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time).On(PAGING + "\n", string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("huawei", time, readTimeout: TimeSpan.FromSeconds(300));

		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => TestSessions.OpenAsync(transport, options));

		Assert.InRange(time.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(25));
	}

	[Theory]
	[InlineData(ConfigSource.Running, "display current-configuration")]
	[InlineData(ConfigSource.Startup, "display saved-configuration")]
	public async Task GetConfigAsyncReadsWithTheDisplayCommand(ConfigSource source, string command)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time).Command(command, "sysname HUAWEI");
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, time);

		string config = await session.GetConfigAsync(source, TestSessions.Token);

		Assert.Contains("sysname HUAWEI", config, StringComparison.Ordinal);
		Assert.Contains(command + "\n", transport.Writes);
	}

	[Theory]
	[InlineData("Warning: The configuration will be written. Continue? [Y/N]:")]
	[InlineData("Are you sure to continue?[Y/N]")]
	public async Task SendConfigAsyncSaveAnswersTheQuestionAfterASlowWrite(string question)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time).On("save\n", "save\r\n" + question);
		_ = transport.On("y", [new ScriptChunk("y\r\nSaved.\r\n<HUAWEI>", TimeSpan.FromSeconds(60))])
			.On("y\n", [new ScriptChunk("y\r\nSaved.\r\n<HUAWEI>", TimeSpan.FromSeconds(60))]);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("huawei", time, readTimeout: TimeSpan.FromSeconds(5)));

		_ = await session.SendConfigAsync(["sysname HUAWEI"], new ConfigOptions { SaveAfter = true }, TestSessions.Token);

		Assert.Contains(transport.Writes, static write => write.StartsWith('y'));
		Assert.Contains("system-view\n", transport.Writes);
		Assert.Contains("return\n", transport.Writes);
	}

	[Fact]
	public async Task SendConfigAsyncSaveWithoutQuestionAnswersNothing()
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time).Command("save", "Saved.");
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, time);

		_ = await session.SendConfigAsync(["sysname HUAWEI"], new ConfigOptions { SaveAfter = true }, TestSessions.Token);

		Assert.DoesNotContain(transport.Writes, static write => write.StartsWith('y'));
	}

	[Theory]
	[InlineData("Error: Wrong parameter found at '^' position.", true)]
	[InlineData("  Error: Wrong parameter found.", true)]
	[InlineData("Info: the last Error: was cleared.", false)]
	[InlineData("error: in lower case", false)]
	public async Task SendConfigAsyncOnlyAnErrorLineRejects(string reply, bool rejected)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time).Command("bad line", reply);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, time);

		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["bad line"], cancellationToken: TestSessions.Token));

		Assert.Equal(rejected, failure is DeviceConfigException);
		Assert.True(failure is null or DeviceConfigException);
	}

	[Fact]
	public async Task SendConfigAsyncVrpv8CommitsWithTheQuotedCommentAndEndsInTheUserView()
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, time);

		_ = await session.SendConfigAsync(["sysname HUAWEI"], new ConfigOptions { CommitAfter = true, CommitComment = "it's two words" }, TestSessions.Token);

		int commit = Position(transport, "commit description \"it's two words\"\n");
		Assert.True(commit > Position(transport, "sysname HUAWEI\n"));
		Assert.True(commit < Position(transport, "return\n"));
		Assert.Equal("<HUAWEI>", transport.Prompt);
	}

	[Theory]
	[InlineData("a \"quote\"")]
	[InlineData("a back\\slash")]
	[InlineData("a\ttab")]
	public async Task SendConfigAsyncVrpv8CommentThatBreaksTheLineWritesNothing(string comment)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, time);
		int written = transport.Writes.Count;

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["sysname HUAWEI"], new ConfigOptions { CommitAfter = true, CommitComment = comment }, TestSessions.Token));

		Assert.Equal(written, transport.Writes.Count);
	}

	[Fact]
	public async Task SendConfigAsyncVrpv8ErrorLineInTheCommitReplyFails()
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time).On("commit\n", "commit\r\nError: Commit failed.\r\n[*HUAWEI]");
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, time);

		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["sysname HUAWEI"], new ConfigOptions { CommitAfter = true }, TestSessions.Token));

		Assert.Contains("Commit failed.", failure.Output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SendConfigAsyncVrpv8CommitThatDoesNotReachTheUserViewIsNotASuccess()
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time).On("return\n", "return\r\n[~HUAWEI]");
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, time);

		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => session.SendConfigAsync(["sysname HUAWEI"], new ConfigOptions { CommitAfter = true }, TestSessions.Token));
	}

	[Theory]
	[InlineData(110, true)]
	[InlineData(130, false)]
	public async Task SendConfigAsyncVrpv8CommitWaitsItsOwnTime(int delaySeconds, bool succeeds)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Device(time)
			.On("commit\n", [new ScriptChunk("commit\r\n"), new ScriptChunk("[~HUAWEI]", TimeSpan.FromSeconds(delaySeconds))]);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("huawei_vrpv8", time, readTimeout: TimeSpan.FromSeconds(5)));

		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["sysname HUAWEI"], new ConfigOptions { CommitAfter = true }, TestSessions.Token));

		Assert.Equal(succeeds, failure is null);
		Assert.True(failure is null or DeviceCommitOutcomeUnknownException);
	}

	[Fact]
	public async Task ConnectAsyncTelnetLoginEndsAtThePromptOfThePlatform()
	{
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, "<HUAWEI>").Emit("Mention of a password: in a banner.\r\nUSERNAME:");
		_ = transport.On("netops\n", "netops\r\nPassword:")
			.On(TestSessions.PASSWORD + "\n", "\r\nLast login [console]")
			.On("\r", "\r\n<HUAWEI>");

		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, time, TransportDescriptor.ForTelnetLike());

		// A line that only ends in a bracket is not the end of the login: the silent device is woken and then shows its prompt.
		Assert.Equal(["netops\n", TestSessions.PASSWORD + "\n", "\r"], transport.Writes.Take(3));
	}

	// A device that shows the view it is in: system-view and return change the prompt, every line is echoed.
	private static ScriptedDeviceTransport Device(ManualTimeProvider time)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, "<HUAWEI>").Emit("\r\n<HUAWEI>");
		transport.Responder = write =>
		{
			transport.Prompt = write switch
			{
				"system-view\n" => "[~HUAWEI]",
				"return\n" => "<HUAWEI>",
				_ => transport.Prompt,
			};
			return null;
		};

		return transport;
	}

	private static int Position(ScriptedDeviceTransport transport, string write)
	{
		int position = transport.Writes.ToList().IndexOf(write);
		Assert.True(position >= 0, $"Not written: {write}");
		return position;
	}
}
