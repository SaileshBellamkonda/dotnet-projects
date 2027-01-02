// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>Everything that is refused is refused before a process starts: the deny by default rule of the step.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PowerShellRefusalTests
{
	private static async Task<string> RefusedAsync(PowerShellStepsHost host, PowerShellInvokeRequestV1 request)
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.InvokeAsync(request)).ConfigureAwait(true);
		Assert.Empty(host.Started);
		Assert.DoesNotContain(PowerShellStepsHost.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(PowerShellStepsHost.API_TOKEN, failure.Message, StringComparison.Ordinal);
		return failure.Message;
	}

	[Theory]
	[InlineData("missing")]
	[InlineData("SAY")]
	[InlineData("say.ps1")]
	[InlineData("../outside/out.ps1")]
	[InlineData("")]
	public async Task AScriptThatIsNotConfigured_IsRefused(string script)
	{
		using PowerShellStepsHost host = new();

		Assert.Contains("no configured script", await RefusedAsync(host, new PowerShellInvokeRequestV1(script)), StringComparison.Ordinal);
	}

	[Fact]
	public async Task EmptyOptions_RefuseEverything()
	{
		using PowerShellStepsHost host = new(static (options, _) =>
		{
			options.Scripts.Clear();
			options.AllowedHosts.Clear();
			options.PwshPath = string.Empty;
			options.ScriptRoot = string.Empty;
		});

		_ = await RefusedAsync(host, new PowerShellInvokeRequestV1("say"));
	}

	[Fact]
	public async Task NoPwshPath_IsRefused()
	{
		using PowerShellStepsHost host = new(static (options, _) => options.PwshPath = string.Empty);

		Assert.Contains("PwshPath", await RefusedAsync(host, new PowerShellInvokeRequestV1("say")), StringComparison.Ordinal);
	}

	[Fact]
	public async Task NoScriptRoot_IsRefused()
	{
		using PowerShellStepsHost host = new(static (options, _) => options.ScriptRoot = string.Empty);

		Assert.Contains("ScriptRoot", await RefusedAsync(host, new PowerShellInvokeRequestV1("say")), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("../outside/out.ps1")]
	[InlineData("missing.ps1")]
	[InlineData("say.txt")]
	public async Task AScriptFileOutsideTheRootOrNotAScript_IsRefused(string file)
	{
		using PowerShellStepsHost host = new((options, self) =>
		{
			_ = PowerShellStepsHost.Write(Path.Join(self.Root, "say.txt"), "'text'");
			options.Scripts["say"].File = file;
		});

		_ = await RefusedAsync(host, new PowerShellInvokeRequestV1("say"));
	}

	[Fact]
	public async Task ALinkThatLeavesTheRoot_IsRefused()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A link needs a privilege on Windows.");
		using PowerShellStepsHost host = new((options, self) =>
		{
			_ = File.CreateSymbolicLink(Path.Join(self.Root, "linked.ps1"), Path.Join(self.Outside, "out.ps1"));
			options.Scripts["say"].File = "linked.ps1";
		});

		_ = await RefusedAsync(host, new PowerShellInvokeRequestV1("say"));
	}

	[Theory]
	[InlineData("Other")]
	[InlineData("Verbose")]
	[InlineData("Nam")]
	public async Task AnUndeclaredParameter_IsRefused(string parameter)
	{
		using PowerShellStepsHost host = new();

		Assert.Contains(
			"declares no parameter",
			await RefusedAsync(host, new PowerShellInvokeRequestV1("say", PowerShellStepsHost.Arguments((parameter, "x")))),
			StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("ApiToken")]
	[InlineData("apitoken")]
	[InlineData("APITOKEN")]
	public async Task ASecretParameterOfTheRequest_IsRefused(string parameter)
	{
		using PowerShellStepsHost host = new();

		Assert.Contains(
			"secret",
			await RefusedAsync(host, new PowerShellInvokeRequestV1("say", PowerShellStepsHost.Arguments((parameter, "x")))),
			StringComparison.Ordinal);
	}

	[Fact]
	public async Task AParameterPassedTwiceInAnotherCase_IsRefused()
	{
		using PowerShellStepsHost host = new();

		Assert.Contains(
			"twice",
			await RefusedAsync(host, new PowerShellInvokeRequestV1("say", PowerShellStepsHost.Arguments(("Name", "a"), ("name", "b")))),
			StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(3601)]
	public async Task ATimeoutOutOfRange_IsRefused(int seconds)
	{
		using PowerShellStepsHost host = new();

		_ = await RefusedAsync(host, new PowerShellInvokeRequestV1("say") { Timeout = TimeSpan.FromSeconds(seconds) });
	}

	[Theory]
	[InlineData(" ")]
	[InlineData("a\nb")]
	public async Task ABadIdempotencyKey_IsRefused(string key)
	{
		using PowerShellStepsHost host = new();

		_ = await RefusedAsync(host, new PowerShellInvokeRequestV1("say") { IdempotencyKey = key });
	}

	[Fact]
	public async Task ALocalRun_IsRefusedWithoutAllowLocal()
	{
		using PowerShellStepsHost host = new(static (options, _) => options.Scripts["say"].AllowLocal = false);

		Assert.Contains("AllowLocal", await RefusedAsync(host, new PowerShellInvokeRequestV1("say")), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("linux")]
	[InlineData("Linux")]
	public async Task ATargetTheScriptDoesNotAllow_IsRefused(string target)
	{
		using PowerShellStepsHost host = new(static (options, _) => options.Scripts["say"].AllowedTargets.Clear());

		Assert.Contains("does not allow this target", await RefusedAsync(host, new PowerShellInvokeRequestV1("say", Target: target)), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("other.example.test")]
	[InlineData("-oProxyCommand=touch")]
	[InlineData("deploy@linux.example.test")]
	[InlineData("linux.example.test other")]
	public async Task AHostThatIsNotAllowed_IsRefused(string hostName)
	{
		using PowerShellStepsHost host = new(settings: (settings, self) => settings["Connections:linux:Host"] = hostName);

		string message = await RefusedAsync(host, new PowerShellInvokeRequestV1("say", Target: "linux"));

		Assert.DoesNotContain(hostName, message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task NoAllowedHosts_RefuseEveryTarget()
	{
		using PowerShellStepsHost host = new(static (options, _) => options.AllowedHosts.Clear());

		Assert.Contains("AllowedHosts", await RefusedAsync(host, new PowerShellInvokeRequestV1("say", Target: "linux")), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Connections:linux:KnownHostsFile", null)]
	[InlineData("Connections:linux:KnownHostsFile", "/nowhere/known_hosts")]
	[InlineData("Connections:linux:KeyFile", null)]
	[InlineData("Connections:linux:Auth:Password", "p")]
	[InlineData("Connections:linux:Port", "0")]
	[InlineData("Connections:linux:Auth:UserName", "-oX=y")]
	[InlineData("Connections:linux:Type", "http")]
	public async Task ASshConnectionThatCannotBeUsed_IsRefused(string setting, string? value)
	{
		using PowerShellStepsHost host = new(settings: (settings, self) =>
		{
			if (value is null)
			{
				_ = settings.Remove(setting);
			}
			else
			{
				settings[setting] = value;
			}
		});

		_ = await RefusedAsync(host, new PowerShellInvokeRequestV1("say", Target: "linux"));
	}

	// ssh splits this setting at spaces, so each part would be read as a file of its own
	[Fact]
	public async Task AKnownHostsPathWithASpace_IsRefused()
	{
		using PowerShellStepsHost host = new(settings: (settings, self) => settings["Connections:linux:KnownHostsFile"]
			= PowerShellStepsHost.Write(Path.Join(self.Outside, "known hosts"), string.Empty));

		Assert.Contains("KnownHostsFile", await RefusedAsync(host, new PowerShellInvokeRequestV1("say", Target: "linux")), StringComparison.Ordinal);
	}

	[Fact]
	public async Task AConnectionThatNamesOtherSteps_IsRefused()
	{
		using PowerShellStepsHost host = new(settings: static (settings, _) => settings["Connections:linux:AllowedSteps:0"] = "Other/*");

		_ = await RefusedAsync(host, new PowerShellInvokeRequestV1("say", Target: "linux"));
	}

	[Fact]
	public async Task AWinRmTargetOnAnotherSystem_IsRefusedAndNamesSsh()
	{
		using PowerShellStepsHost host = new(windows: false);

		Assert.Contains("SSH", await RefusedAsync(host, new PowerShellInvokeRequestV1("say", Target: "windows")), StringComparison.Ordinal);
	}

	[Fact]
	public async Task ASecretParameterThatCannotBeRead_IsRefused()
	{
		using PowerShellStepsHost host = new(static (options, _) => options.Scripts["say"].SecretParameters["ApiToken"] = "secret:config:Tokens:Missing");

		_ = await RefusedAsync(host, new PowerShellInvokeRequestV1("say"));
	}
}
