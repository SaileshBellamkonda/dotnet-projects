// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Testing;

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Tests for <see cref="CsCheckFailureReader"/>, with messages as CsCheck 5 writes them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CsCheckFailureReaderTests
{
	private const string PROJECT = "test/Sample.Tests.csproj";
	private const string METHOD = "Sample.CounterTests.Increment_IsCounted";

	[Theory]
	[InlineData("egAxpGzCH571", "--seed ")]
	[InlineData("61p-apqFle-1", "--seed ")]
	[InlineData("1_Y3afksaS22", "--seed ")]
	[InlineData("bQ5vQNQn--81", "--seed ")]
	[InlineData("-Q5vQNQn0081", "--seed=")]
	public void Read_FailureWithASeed_GivesBothCommands(string seed, string option)
	{
		CsCheckFailure? result = CsCheckFailureReader.Read(Failure(Message(seed)), PROJECT);

		Assert.NotNull(result);
		Assert.Equal(METHOD, result.Test);
		Assert.Equal(seed, result.Seed);
		Assert.Equal($"agentdotnet verify --project {PROJECT} --test {METHOD} {option}{seed}", result.Replay!.Verify);
		Assert.Equal($"dotnet test --project {PROJECT} -e CsCheck_Seed={seed} --filter-method {METHOD}", result.Replay.Raw);
		Assert.Contains("SampleParallel", result.Detail, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("abc; rm -r .")]
	[InlineData("$(whoami)")]
	[InlineData("abc`id`")]
	[InlineData("abc&calc")]
	[InlineData("abc%PATH%")]
	[InlineData("abc def")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public void Read_MalformedSeed_IsNotCopiedIntoACommand(string seed)
	{
		CsCheckFailure? result = CsCheckFailureReader.Read(Failure(Message(seed)), PROJECT);

		Assert.NotNull(result);
		Assert.Null(result.Seed);
		Assert.Null(result.Replay);
		Assert.Contains("unavailable", result.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public void Read_SecondSeedInTheCounterexample_IsIgnored()
	{
		string message = Message("$(x)") + " Set seed: \"egAxpGzCH571\"";

		Assert.Null(CsCheckFailureReader.Read(Failure(message), PROJECT)!.Seed);
	}

	[Theory]
	[InlineData("CsCheck.CsCheckException : Set seed: \"egAxp")]
	[InlineData("CsCheck.CsCheckException : Return values differ")]
	public void Read_CsCheckFailureWithoutASeed_HasNoReplay(string message)
	{
		CsCheckFailure? result = CsCheckFailureReader.Read(Failure(message), PROJECT);

		Assert.NotNull(result);
		Assert.Null(result.Seed);
		Assert.Null(result.Replay);
	}

	[Fact]
	public void Read_AnotherFailure_GivesNothing()
		=> Assert.Null(CsCheckFailureReader.Read(Failure("Assert.Equal() Failure"), PROJECT));

	[Theory]
	[InlineData(null)]
	[InlineData("Sample.Tests.Run; whoami")]
	[InlineData("Sample.Tests.*")]
	[InlineData("--list-tests")]
	[InlineData("Sample.Tests`1.Run")]
	public void Read_MethodThatCannotBeInACommand_HasNoReplay(string? method)
	{
		CsCheckFailure? result = CsCheckFailureReader.Read(Failure(Message("egAxpGzCH571"), method), PROJECT);

		Assert.Equal("egAxpGzCH571", result!.Seed);
		Assert.Null(result.Replay);
	}

	[Fact]
	public void Read_ProjectPathWithASpace_IsQuoted()
	{
		CsCheckFailure? result = CsCheckFailureReader.Read(Failure(Message("egAxpGzCH571")), "my tests/Sample.Tests.csproj");

		Assert.Contains("--project \"my tests/Sample.Tests.csproj\" ", result!.Replay!.Raw, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("a$(id)/Sample.Tests.csproj")]
	[InlineData("a`id`/Sample.Tests.csproj")]
	[InlineData("a\"b/Sample.Tests.csproj")]
	[InlineData("%TEMP%/Sample.Tests.csproj")]
	[InlineData("a\nb/Sample.Tests.csproj")]
	public void Read_ProjectPathThatCannotBeQuoted_HasNoReplay(string project)
		=> Assert.Null(CsCheckFailureReader.Read(Failure(Message("egAxpGzCH571")), project)!.Replay);

	private static TestFailure Failure(string message, string? method = METHOD)
		=> new("Increment is counted", message, null) { Method = method };

	// The report puts the message on one line before it is read.
	private static string Message(string seed)
		=> $"CsCheck.CsCheckException : Set seed: \"{seed}\" or -e CsCheck_Seed={seed} to reproduce (3 shrinks, 93 skipped, 100 total). 1247";
}
