// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Utils.Processes;

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>Runs on the worker with a real pwsh: values are data, and the result is bounded.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PowerShellRealRunTests
{
	internal static string Pwsh()
	{
		string? found = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
			.Select(static folder => Path.Join(folder, OperatingSystem.IsWindows() ? "pwsh.exe" : "pwsh"))
			.FirstOrDefault(File.Exists);
		Assert.SkipWhen(found is null, "pwsh is not installed.");
		return found!;
	}

	private static PowerShellStepsHost Host(string script, Action<PowerShellScriptOptions>? change = null, params string[] parameters)
		=> new(
			(options, self) =>
			{
				PowerShellScriptOptions added = self.AddScript(options, "test", script, parameters);
				change?.Invoke(added);
			},
			pwshPath: Pwsh());

	private static Task<PowerShellInvokeResultV1> RunAsync(PowerShellStepsHost host, params (string, object?)[] values)
		=> host.InvokeAsync(new PowerShellInvokeRequestV1("test", PowerShellStepsHost.Arguments(values)));

	[Fact]
	public async Task AValueThatLooksLikeCode_IsReturnedAsData()
	{
		const string hostile = "'; Write-Output INJECTED; $(Write-Output INJECTED) `n \" & echo INJECTED | iex ${env:PATH}";
		using PowerShellStepsHost host = Host("param($Value) $Value", null, "Value");

		PowerShellInvokeResultV1 result = await RunAsync(host, ("Value", hostile));

		Assert.Equal(hostile, result.Output);
		Assert.Equal(0, result.ExitCode);
	}

	[Fact]
	public async Task ValuesKeepTheirKind()
	{
		using PowerShellStepsHost host = Host(
			"""
			param($Count, $On, $Items, $Map, $Date, $Nothing)
			"$($Count.GetType().Name) $Count"
			"$($On.GetType().Name) $On"
			"$($Items.GetType().Name) $($Items.Count) $($Items[0].GetType().Name)"
			"$($Map['a'].b)"
			"$($Date.GetType().Name) $Date"
			"$($null -eq $Nothing)"
			""",
			null,
			"Count", "On", "Items", "Map", "Date", "Nothing");

		PowerShellInvokeResultV1 result = await RunAsync(
			host,
			("Count", 7),
			("On", true),
			("Items", (string[])["one"]),
			("Map", new Dictionary<string, object> { ["a"] = new Dictionary<string, object> { ["b"] = "deep" } }),
			("Date", "2020-01-02T03:04:05Z"),
			("Nothing", null));

		Assert.Equal(
			["Int32 7", "Boolean True", "Object[] 1 String", "deep", "String 2020-01-02T03:04:05Z", "True"],
			result.Output.ReplaceLineEndings("\n").Split('\n'));
	}

	[Fact]
	public async Task HostMessagesAndWarnings_AreOutput_AndTheConsoleCannotPoseAsTheReport()
	{
		using PowerShellStepsHost host = Host("Write-Host 'to host'; Write-Warning 'careful'; [Console]::WriteLine('direct'); 'returned'");

		PowerShellInvokeResultV1 result = await RunAsync(host);

		Assert.Contains("to host", result.Output, StringComparison.Ordinal);
		Assert.Contains("careful", result.Output, StringComparison.Ordinal);
		Assert.Contains("returned", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("direct", result.Output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheErrorStream_IsReturned_AndFailsTheStepByDefault()
	{
		using PowerShellStepsHost host = Host("Write-Error 'broken'; 'went on'");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(host));
		PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("test") { FailOnError = false });

		Assert.Contains("reported an error", failure.Message, StringComparison.Ordinal);
		Assert.Contains("broken", result.Errors, StringComparison.Ordinal);
		Assert.Contains("went on", result.Output, StringComparison.Ordinal);
		Assert.Equal(0, result.ExitCode);
	}

	[Fact]
	public async Task ExitAndThrow_GiveAnExitCode()
	{
		using PowerShellStepsHost exits = Host("'before'; exit 5");
		using PowerShellStepsHost throws = Host("'before'; throw 'stopped here'");

		PowerShellInvokeResultV1 exited = await exits.InvokeAsync(new PowerShellInvokeRequestV1("test") { FailOnError = false });
		PowerShellInvokeResultV1 thrown = await throws.InvokeAsync(new PowerShellInvokeRequestV1("test") { FailOnError = false });

		Assert.Equal(5, exited.ExitCode);
		Assert.Equal("before", exited.Output);
		Assert.Equal(1, thrown.ExitCode);
		Assert.Contains("stopped here", thrown.Errors, StringComparison.Ordinal);
	}

	[Fact]
	public async Task OutputPastTheCap_IsCut()
	{
		using PowerShellStepsHost host = new(
			(options, self) =>
			{
				options.MaxOutputLength = 100;
				_ = self.AddScript(options, "test", "1..100000 | ForEach-Object { \"line $_\" }");
			},
			pwshPath: Pwsh());

		PowerShellInvokeResultV1 result = await RunAsync(host);

		Assert.True(result.Truncated);
		Assert.Equal(100, result.Output.Length);
	}

	[Fact]
	public async Task SecretParameters_AreGivenToTheScript_AndRedactedEverywhere()
	{
		using PowerShellStepsHost host = Host(
			"param($Token) \"length $($Token.Length)\"; Write-Host \"is $Token\"; Write-Error \"bad $Token\"; throw \"threw $Token\"",
			static script => script.SecretParameters["Token"] = "secret:config:Tokens:Api");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(host));
		PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("test") { FailOnError = false });

		Assert.Contains($"length {PowerShellStepsHost.API_TOKEN.Length}", result.Output, StringComparison.Ordinal);
		Assert.Contains("is [redacted]", result.Output, StringComparison.Ordinal);
		Assert.Contains("threw [redacted]", result.Errors, StringComparison.Ordinal);
		string everything = result.Output + result.Errors + failure + string.Join('\n', host.Log.Entries);
		Assert.DoesNotContain(PowerShellStepsHost.API_TOKEN, everything, StringComparison.Ordinal);
	}

	// A stand-in for ssh says far more than the report may hold before it gives its reason
	[Fact]
	public async Task ALongRefusalOfSsh_IsStillReportedAsItsKind()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in for ssh is a shell script.");
		DirectoryInfo folder = Directory.CreateTempSubdirectory("pwsh-fake-ssh-");
		try
		{
			string ssh = PowerShellStepsHost.Write(
				Path.Join(folder.FullName, "ssh"),
				"#!/bin/sh\nhead -c 200000 /dev/zero | tr '\\0' 'x' >&2\necho >&2\necho 'Host key verification failed.' >&2\nexit 255\n");
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(ssh, UnixFileMode.UserRead | UnixFileMode.UserExecute);
			}

			using PowerShellStepsHost host = new(
				static (options, _) => options.MaxOutputLength = 100,
				program: request => ProcessRunner.RunAsync(WithSshFrom(folder.FullName, request), TestContext.Current.CancellationToken),
				pwshPath: Pwsh());

			StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
				() => host.InvokeAsync(new PowerShellInvokeRequestV1("say", Target: "linux")));

			Assert.Contains("host key", failure.Message, StringComparison.Ordinal);
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	private static ProcessRunRequest WithSshFrom(string folder, ProcessRunRequest request)
	{
		Dictionary<string, string> environment = new(request.Environment, StringComparer.OrdinalIgnoreCase);
		environment["PATH"] = folder + Path.PathSeparator + environment["PATH"];
		return new ProcessRunRequest
		{
			FileName = request.FileName,
			Arguments = request.Arguments,
			WorkingDirectory = request.WorkingDirectory,
			Environment = environment,
			StandardInput = request.StandardInput,
			Timeout = request.Timeout,
			MaxOutputLength = request.MaxOutputLength,
		};
	}

	[Fact]
	public async Task TheEnvironmentIsBuilt_AndTheIdempotencyKeyIsSet()
	{
		// A name of this run only: the variable is one of the whole test process
		string variable = "GB_TEST_PWSH_" + Guid.NewGuid().ToString("N");
		Environment.SetEnvironmentVariable(variable, "of the worker");
		try
		{
			using PowerShellStepsHost host = Host($"\"[$env:{variable}] [$env:GB_IDEMPOTENCY_KEY]\"");

			PowerShellInvokeResultV1 result = await host.InvokeAsync(new PowerShellInvokeRequestV1("test") { IdempotencyKey = "k-1" });

			Assert.Equal("[] [k-1]", result.Output);
		}
		finally
		{
			Environment.SetEnvironmentVariable(variable, null);
		}
	}

	[Fact]
	public async Task ARunPastItsTimeout_IsEnded()
	{
		using PowerShellStepsHost host = Host("Start-Sleep -Seconds 60");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.InvokeAsync(new PowerShellInvokeRequestV1("test") { Timeout = TimeSpan.FromSeconds(3) }));

		Assert.Contains("longer than", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Cancellation_EndsTheChildProcesses()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The test looks a process up in /proc.");
		using PowerShellStepsHost host = new(
			(options, self) => _ = self.AddScript(
				options, "test", "param($File) $child = Start-Process sleep 60 -PassThru; Set-Content -LiteralPath $File $child.Id; Start-Sleep 60", "File"),
			pwshPath: Pwsh());
		string file = Path.Join(host.Outside, "child.pid");
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		Task<PowerShellInvokeResultV1> run = host.Steps.InvokeV1Async(
			new PowerShellInvokeRequestV1("test", PowerShellStepsHost.Arguments(("File", file))), context: null, cancel.Token);
		while (!File.Exists(file) || new FileInfo(file).Length == 0)
		{
			// A run that ended will never write the file
			Assert.False(run.IsCompleted, "The script ended before it wrote the id of its child.");
			await Task.Delay(100, TestContext.Current.CancellationToken);
		}

		int child = int.Parse(await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
		for (int attempt = 0; attempt < 50 && Directory.Exists($"/proc/{child}") && !IsZombie(child); attempt++)
		{
			await Task.Delay(100, TestContext.Current.CancellationToken);
		}

		Assert.True(!Directory.Exists($"/proc/{child}") || IsZombie(child));
	}

	private static bool IsZombie(int id)
		=> File.ReadAllText($"/proc/{id}/stat").Split(')')[^1].TrimStart().StartsWith('Z');
}
