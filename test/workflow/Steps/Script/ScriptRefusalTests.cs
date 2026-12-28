// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Script;

/// <summary>What <c>Script/Run</c> refuses before it starts a program. Each case is a way to run something that was not configured.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptRefusalTests : IDisposable
{
	private readonly ScriptStepsHost _host = new();

	/// <summary>A command is a configured name: not a path, and not the name in another case.</summary>
	[Theory]
	[InlineData("other")]
	[InlineData("FIXED")]
	[InlineData("/bin/sh")]
	[InlineData("")]
	public async Task RunV1Async_UnknownCommand_IsRefused(string command)
		=> await AssertRefusedAsync(new ScriptRunRequestV1(command)).ConfigureAwait(true);

	[Fact]
	public async Task RunV1Async_ArgumentsWhileNotAllowed_AreRefused()
		=> await AssertRefusedAsync(new ScriptRunRequestV1("fixed", ["one"])).ConfigureAwait(true);

	/// <summary>
	/// The whole argument has to match. A trailing newline is refused although <c>$</c> would accept it, and one refused
	/// argument refuses the request.
	/// </summary>
	[Theory]
	[InlineData("ABC")]
	[InlineData("abc1")]
	[InlineData("-abc")]
	[InlineData("abc;id")]
	[InlineData("abc def")]
	[InlineData("abc\n")]
	[InlineData("\nabc")]
	[InlineData("abc\nid")]
	[InlineData("")]
	public async Task RunV1Async_ArgumentOutsideThePattern_IsRefused(string argument)
		=> await AssertRefusedAsync(new ScriptRunRequestV1("words", ["fine", argument])).ConfigureAwait(true);

	/// <summary>A shell or an interpreter runs what it reads from its input, so a command takes none unless it says so.</summary>
	[Theory]
	[InlineData("echo")]
	[InlineData("")]
	public async Task RunV1Async_StandardInputWhileNotAllowed_IsRefused(string input)
	{
		StepFailureException failure = await AssertRefusedAsync(new ScriptRunRequestV1("fixed", StandardInput: input)).ConfigureAwait(true);

		Assert.Contains("standard input", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunV1Async_NullArgument_IsRefused()
		=> await AssertRefusedAsync(new ScriptRunRequestV1("words", [null!])).ConfigureAwait(true);

	/// <summary>
	/// Only the names a command lists may be set, so that a request cannot change what a program loads. The failure does
	/// not repeat the value, which may be a secret.
	/// </summary>
	[Theory]
	[InlineData("LD_PRELOAD")]
	[InlineData("PATH")]
	[InlineData("GB_TEST_ALLOWED_TOO")]
	[InlineData("GB_IDEMPOTENCY_KEY")]
	public async Task RunV1Async_EnvironmentNameNotAllowed_IsRefused(string name)
	{
		ScriptRunRequestV1 request = new("environment", Environment: new Dictionary<string, string> { [name] = "hidden-value" });

		StepFailureException failure = await AssertRefusedAsync(request).ConfigureAwait(true);

		Assert.DoesNotContain("hidden-value", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunV1Async_WorkingFolderOutsideTheRoots_IsRefused()
		=> await AssertRefusedAsync(new ScriptRunRequestV1("fixed", WorkingDirectory: _host.Outside)).ConfigureAwait(true);

	/// <summary>A relative path, a way out by <c>..</c> and a folder that does not exist are no working folders.</summary>
	[Theory]
	[InlineData("work")]
	[InlineData("{root}/../outside")]
	[InlineData("{root}/missing")]
	public async Task RunV1Async_UnusableWorkingFolder_IsRefused(string folder)
	{
		ArgumentNullException.ThrowIfNull(folder);
		string path = folder.Replace("{root}", _host.Root, StringComparison.Ordinal);

		await AssertRefusedAsync(new ScriptRunRequestV1("fixed", WorkingDirectory: path)).ConfigureAwait(true);
	}

	[Fact]
	public async Task RunV1Async_WorkingFolderThatLinksOut_IsRefused()
	{
		string link = Path.Join(_host.Root, "link");
		try
		{
			_ = Directory.CreateSymbolicLink(link, _host.Outside);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}

		await AssertRefusedAsync(new ScriptRunRequestV1("fixed", WorkingDirectory: link)).ConfigureAwait(true);
	}

	/// <summary>With no working root, a request cannot name a working folder.</summary>
	[Fact]
	public async Task RunV1Async_WorkingFolderWithoutRoots_IsRefused()
	{
		using ScriptStepsHost host = new(static options => options.AllowedWorkingRoots.Clear());

		await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(new ScriptRunRequestV1("fixed", WorkingDirectory: host.Root)))
			.ConfigureAwait(true);
		Assert.False(File.Exists(host.Marker));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	public async Task RunV1Async_TimeoutNotPositive_IsRefused(int seconds)
		=> await AssertRefusedAsync(new ScriptRunRequestV1("fixed", Timeout: TimeSpan.FromSeconds(seconds))).ConfigureAwait(true);

	[Fact]
	public async Task RunV1Async_ProgramThatDoesNotExist_Fails()
	{
		using ScriptStepsHost host = new(static options =>
			options.Commands["missing"] = ScriptStepsHost.Command(Path.Join(Path.GetTempPath(), "script-steps-no-such-program")));

		await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync("missing")).ConfigureAwait(true);
	}

	public void Dispose() => _host.Dispose();

	/// <summary>Runs a request that must fail without the program having started.</summary>
	private async Task<StepFailureException> AssertRefusedAsync(ScriptRunRequestV1 request)
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => _host.RunAsync(request)).ConfigureAwait(true);
		Assert.False(File.Exists(_host.Marker));
		return failure;
	}
}
