// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>Scripts over PowerShell SSH remoting against a real server, with strict host key checking.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PowerShellSshTests(PowerShellSshServerFixture server) : IClassFixture<PowerShellSshServerFixture>
{
	private PowerShellStepsHost Host(string script, string? knownHosts = null, params string[] parameters)
		=> new(
			(options, self) =>
			{
				options.AllowedHosts.Add(server.Host);
				PowerShellScriptOptions added = self.AddScript(options, "test", script, parameters);
				added.AllowLocal = false;
				added.AllowedTargets.Add("linux");
				added.SecretParameters["ApiToken"] = "secret:config:Tokens:Api";
			},
			(settings, _) =>
			{
				settings["Connections:linux:Host"] = server.Host;
				settings["Connections:linux:Port"] = server.Port.ToString(CultureInfo.InvariantCulture);
				settings["Connections:linux:KeyFile"] = server.KeyFile;
				settings["Connections:linux:KnownHostsFile"] = knownHosts ?? server.KnownHosts;
			},
			pwshPath: PowerShellRealRunTests.Pwsh());

	[Fact]
	public async Task Ssh_RunsTheScriptOnTheServer_WithItsParametersAsData()
	{
		const string hostile = "'; Write-Output INJECTED; $(hostname) `n \" & echo x";
		using PowerShellStepsHost host = Host(
			"param($Value, $ApiToken) $Value; [Environment]::UserName; \"token $ApiToken\"; \"key $env:GB_IDEMPOTENCY_KEY\"; Write-Host 'to host'",
			null,
			"Value");

		PowerShellInvokeResultV1 result = await host.InvokeAsync(
			new PowerShellInvokeRequestV1("test", PowerShellStepsHost.Arguments(("Value", hostile)), "linux") { IdempotencyKey = "k-9" });

		Assert.Equal(
			[hostile, "deploy", "token [redacted]", "key k-9", "to host"],
			result.Output.ReplaceLineEndings("\n").Split('\n'));
		Assert.Equal(0, result.ExitCode);
		string left = await server.ExecAsync("ls -d /tmp/gb-pwsh-* 2>/dev/null | wc -l", TestContext.Current.CancellationToken);
		Assert.Equal("0", left.Trim());
	}

	// 448 is 0700: nobody else on the target can read or swap the copied script
	[Fact]
	public async Task Ssh_TheFolderOfTheCopiedScript_IsForItsAccountOnly()
	{
		using PowerShellStepsHost host = Host("[int][System.IO.File]::GetUnixFileMode($PSScriptRoot)");

		PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("test", Target: "linux"));

		Assert.Equal("448", result.Output);
	}

	[Fact]
	public async Task Ssh_ReturnsTheExitCodeAndTheErrors()
	{
		using PowerShellStepsHost host = Host("Write-Error 'remote broke'; exit 4");

		PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("test", Target: "linux") { FailOnError = false });

		Assert.Equal(4, result.ExitCode);
		Assert.Contains("remote broke", result.Errors, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Ssh_AnUnknownHostKey_IsRefused()
	{
		using PowerShellStepsHost host = Host("'never'", server.WrongKnownHosts);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.InvokeAsync(new PowerShellInvokeRequestV1("test", Target: "linux")));

		Assert.Contains("host key", failure.Message, StringComparison.Ordinal);
	}

	// The key of the server is not added to an empty file, so the second run is refused like the first
	[Fact]
	public async Task Ssh_AnEmptyKnownHostsFile_IsRefused_AndStaysEmpty()
	{
		string empty = Path.Join(Path.GetDirectoryName(server.KnownHosts), "known_hosts_empty");
		await File.WriteAllTextAsync(empty, string.Empty, TestContext.Current.CancellationToken);
		using PowerShellStepsHost host = Host("'never'", empty);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.InvokeAsync(new PowerShellInvokeRequestV1("test", Target: "linux")));
		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.InvokeAsync(new PowerShellInvokeRequestV1("test", Target: "linux")));

		Assert.Equal(0, new FileInfo(empty).Length);
	}

	[Fact]
	public async Task Ssh_TheTester_AcceptsTheServerAndRefusesAWrongHostKey()
	{
		using PowerShellStepsHost good = Host("'unused'");
		using PowerShellStepsHost wrong = Host("'unused'", server.WrongKnownHosts);

		ConnectionTestResult accepted = await TestAsync(good);
		ConnectionTestResult refused = await TestAsync(wrong);

		Assert.True(accepted.Succeeded);
		Assert.Equal(ConnectionFailureReason.RequestRefused, refused.Reason);
	}

	private static async Task<ConnectionTestResult> TestAsync(PowerShellStepsHost host)
	{
		IConnectionTester tester = host.Services.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "pssh");
		ConnectionDefinition connection = (await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync("linux", TestContext.Current.CancellationToken).ConfigureAwait(true))!;
		return await tester.TestAsync(connection, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}
}
