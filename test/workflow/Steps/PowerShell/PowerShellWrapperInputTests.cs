// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Utils.Processes;

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>What the wrapper is given, and what the step makes of its report, with a program that is not started.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PowerShellWrapperInputTests
{
	private static string Everything(ProcessRunRequest request) => string.Join(' ', [request.FileName, .. request.Arguments, .. request.Environment.Values]);

	[Fact]
	public async Task NoValueAndNoSecret_IsPartOfTheCommandLineOrTheEnvironment()
	{
		using PowerShellStepsHost host = new(windows: true);

		_ = await host.InvokeAsync(new PowerShellInvokeRequestV1("say", PowerShellStepsHost.Arguments(("Name", "from-request")), "windows"));

		ProcessRunRequest started = Assert.Single(host.Started);
		Assert.Equal(["-NoLogo", "-NoProfile", "-NonInteractive", "-File"], started.Arguments.Take(4));
		foreach (string value in (string[])["from-request", PowerShellStepsHost.PASSWORD, PowerShellStepsHost.API_TOKEN, "win.example.test", "say.ps1"])
		{
			Assert.DoesNotContain(value, Everything(started), StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task AWinRmTarget_GoesToStandardInput_WithSslAndTheDefaultPort()
	{
		using PowerShellStepsHost host = new(windows: true);

		_ = await host.InvokeAsync(new PowerShellInvokeRequestV1("say", PowerShellStepsHost.Arguments(("Name", "n")), "windows")
		{
			IdempotencyKey = "key-1",
		});

		using JsonDocument input = JsonDocument.Parse(Assert.Single(host.Started).StandardInput!);
		JsonElement target = input.RootElement.GetProperty("target");
		Assert.Equal("winrm", target.GetProperty("type").GetString());
		Assert.Equal("win.example.test", target.GetProperty("host").GetString());
		Assert.Equal(5986, target.GetProperty("port").GetInt32());
		Assert.True(target.GetProperty("useSsl").GetBoolean());
		Assert.Equal(PowerShellStepsHost.PASSWORD, target.GetProperty("password").GetString());
		Assert.Equal("key-1", input.RootElement.GetProperty("idempotencyKey").GetString());
		Assert.Equal("n", input.RootElement.GetProperty("parameters").GetProperty("Name").GetString());
		Assert.Equal(PowerShellStepsHost.API_TOKEN, input.RootElement.GetProperty("parameters").GetProperty("ApiToken").GetString());
	}

	[Fact]
	public async Task ASshTarget_CarriesTheKnownHostsFile_AndNoPassword()
	{
		using PowerShellStepsHost host = new();

		_ = await host.InvokeAsync(new PowerShellInvokeRequestV1("say", Target: "linux"));

		using JsonDocument input = JsonDocument.Parse(Assert.Single(host.Started).StandardInput!);
		JsonElement target = input.RootElement.GetProperty("target");
		Assert.Equal(22, target.GetProperty("port").GetInt32());
		Assert.Equal(host.KnownHosts, target.GetProperty("knownHostsFile").GetString());
		Assert.Equal(JsonValueKind.Null, target.GetProperty("password").ValueKind);
	}

	[Theory]
	[InlineData("version", "pwsh 7.3")]
	[InlineData("hostkey", "host key")]
	[InlineData("auth", "sign-in")]
	[InlineData("connect", "could not be opened")]
	[InlineData("remote", "could not be run")]
	public async Task ASessionThatFails_FailsTheStep_WithoutTheTextOfTheServer(string status, string expected)
	{
		using PowerShellStepsHost host = new(
			program: request => Task.FromResult(PowerShellStepsHost.Report(request, status, errors: "linux.example.test said no", failed: true)));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.InvokeAsync(new PowerShellInvokeRequestV1("say", Target: "linux") { FailOnError = false }));

		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("example", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheSecretsOfTheRun_AreTakenOutOfTheResult()
	{
		string echoed = $"token {PowerShellStepsHost.API_TOKEN} password {PowerShellStepsHost.PASSWORD}";
		using PowerShellStepsHost host = new(
			program: request => Task.FromResult(PowerShellStepsHost.Report(request, "ok", echoed, echoed)), windows: true);

		PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("say", Target: "windows"));

		Assert.Equal("token [redacted] password [redacted]", result.Output);
		Assert.Equal("token [redacted] password [redacted]", result.Errors);
	}

	[Fact]
	public async Task AFailedScript_PutsNoSecretIntoTheFailureOrTheLog()
	{
		using PowerShellStepsHost host = new(program: request => Task.FromResult(
			PowerShellStepsHost.Report(request, "ok", PowerShellStepsHost.API_TOKEN, "bad " + PowerShellStepsHost.API_TOKEN, exitCode: 3, failed: true)));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.InvokeAsync(new PowerShellInvokeRequestV1("say")));

		Assert.Contains("exit code 3", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(PowerShellStepsHost.API_TOKEN, failure.ToString(), StringComparison.Ordinal);
		Assert.NotEmpty(host.Log.Entries);
		Assert.DoesNotContain(PowerShellStepsHost.API_TOKEN, string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
	}

	[Fact]
	public async Task ASecretCutByTheCap_IsNotReturnedInPart()
	{
		string text = new string('a', 40) + PowerShellStepsHost.API_TOKEN;
		using PowerShellStepsHost host = new(
			static (options, _) => options.MaxOutputLength = 40,
			program: request => Task.FromResult(PowerShellStepsHost.Report(request, "ok", text[..48], cut: true)));

		PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("say"));

		Assert.True(result.Truncated);
		Assert.DoesNotContain("tok-", result.Output, StringComparison.Ordinal);
		Assert.True(result.Output.Length <= 40);
	}

	// The secret is whole in what the wrapper kept, but lies across the place where the tail is dropped
	[Fact]
	public async Task AWholeSecretAcrossTheDroppedTail_IsNotReturnedInPart()
	{
		string text = new string('a', 20) + PowerShellStepsHost.API_TOKEN + "bbbb";
		using PowerShellStepsHost host = new(
			static (options, _) => options.MaxOutputLength = 40,
			program: request => Task.FromResult(PowerShellStepsHost.Report(request, "ok", text, text, cut: true)));

		PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("say"));

		Assert.True(result.Truncated);
		Assert.DoesNotContain("tok-", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("tok-", result.Errors, StringComparison.Ordinal);
		// The 16 characters of the longest secret are dropped from the redacted text, not from the text before
		Assert.StartsWith(new string('a', 18), result.Output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task OmitOutput_LeavesBothTextsOut()
	{
		using PowerShellStepsHost host = new(program: request => Task.FromResult(PowerShellStepsHost.Report(request, "ok", "out", "err")));

		PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("say") { OmitOutput = true });

		Assert.Equal(string.Empty, result.Output);
		Assert.Equal(string.Empty, result.Errors);
	}

	[Fact]
	public async Task AnErrorOfTheScript_PassesWhenFailOnErrorIsOff()
	{
		using PowerShellStepsHost host = new(
			program: request => Task.FromResult(PowerShellStepsHost.Report(request, "ok", "out", "err", exitCode: 2, failed: true)));

		PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("say") { FailOnError = false });

		Assert.Equal(2, result.ExitCode);
		Assert.Equal("err", result.Errors);
	}

	[Fact]
	public async Task ARunThatTimesOut_Fails()
	{
		using PowerShellStepsHost host = new(program: static _ =>
			Task.FromResult(new ProcessRunResult(-1, string.Empty, string.Empty, false, true, ProcessStop.Killed, TimeSpan.Zero)));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.InvokeAsync(new PowerShellInvokeRequestV1("say")));

		Assert.Contains("longer than", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AProgramWithoutAReport_Fails_WithoutItsText()
	{
		using PowerShellStepsHost host = new(program: static _ =>
			Task.FromResult(new ProcessRunResult(1, "x " + PowerShellStepsHost.API_TOKEN, "y", false, false, ProcessStop.None, TimeSpan.Zero)));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.InvokeAsync(new PowerShellInvokeRequestV1("say")));

		Assert.Contains("no result", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(PowerShellStepsHost.API_TOKEN, failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("pssh")]
	[InlineData("winrm")]
	public async Task TheTester_ReportsWhatTheWrapperSaw(string type)
	{
		using PowerShellStepsHost host = new(windows: true);
		IConnectionTester tester = host.Services.GetServices<IConnectionTester>().Single(candidate => candidate.Type == type);
		ConnectionDefinition connection = (await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync(type == "pssh" ? "linux" : "windows", TestContext.Current.CancellationToken))!;

		ConnectionTestResult result = await tester.TestAsync(connection, TestContext.Current.CancellationToken);

		Assert.True(result.Succeeded);
		using JsonDocument input = JsonDocument.Parse(Assert.Single(host.Started).StandardInput!);
		Assert.False(input.RootElement.TryGetProperty("script", out _));
	}
}
