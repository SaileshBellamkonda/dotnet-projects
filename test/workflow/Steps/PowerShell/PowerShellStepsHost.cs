// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

using GoldBull.Utils.Processes;
using GoldBull.Workflow.Steps.PowerShell.Internal;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>The PowerShell step as a host registers it, with scripts and connections in a temporary folder.</summary>
internal sealed class PowerShellStepsHost : IDisposable
{
	public const string PASSWORD = "zq9 winrm secret";
	public const string API_TOKEN = "tok-7f3c1a9e55d2";

	private readonly DirectoryInfo _temporary = Directory.CreateTempSubdirectory("pwsh-steps-");
	private readonly ServiceProvider _provider;

	public PowerShellStepsHost(
		Action<PowerShellStepOptions, PowerShellStepsHost>? configure = null,
		Action<Dictionary<string, string?>, PowerShellStepsHost>? settings = null,
		Func<ProcessRunRequest, Task<ProcessRunResult>>? program = null,
		bool windows = false,
		string? pwshPath = null,
		string? serviceKey = null)
	{
		Root = Directory.CreateDirectory(Path.Join(_temporary.FullName, "scripts")).FullName;
		Outside = Directory.CreateDirectory(Path.Join(_temporary.FullName, "outside")).FullName;
		KeyFile = Write(Path.Join(_temporary.FullName, "id_key"), "not a key");
		KnownHosts = Write(Path.Join(_temporary.FullName, "known_hosts"), "");
		_ = Write(Path.Join(Root, "say.ps1"), "param($Name) \"hello $Name\"");
		_ = Write(Path.Join(Outside, "out.ps1"), "'outside'");

		Dictionary<string, string?> configuration = new()
		{
			["Connections:linux:Type"] = "pssh",
			["Connections:linux:Host"] = "linux.example.test",
			["Connections:linux:Auth:UserName"] = "deploy",
			["Connections:linux:KeyFile"] = KeyFile,
			["Connections:linux:KnownHostsFile"] = KnownHosts,
			["Connections:windows:Type"] = "winrm",
			["Connections:windows:Host"] = "win.example.test",
			["Connections:windows:Auth:UserName"] = "DOMAIN\\deploy",
			["Connections:windows:Auth:Password"] = "secret:config:Passwords:Windows",
			["Passwords:Windows"] = PASSWORD,
			["Tokens:Api"] = API_TOKEN,
		};
		settings?.Invoke(configuration, this);

		void Record(ProcessRunRequest request) => Started.Enqueue(request);

		ServiceCollection services = new();
		IConfiguration built = new ConfigurationBuilder().AddInMemoryCollection(configuration).Build();
		_ = services.AddSingleton(built);
		_ = services.AddConnections(built);
		_ = services.AddSingleton<ILogger<PowerShellSteps>>(Log);

		PowerShellLauncher launcher = new() { IsWindows = () => windows };
		if (program is not null || pwshPath is null)
		{
			launcher.RunProgram = (request, _) =>
			{
				Record(request);
				return program?.Invoke(request) ?? Task.FromResult(Report(request, "ok"));
			};
		}
		else
		{
			launcher.RunProgram = (request, cancellationToken) =>
			{
				Record(request);
				return ProcessRunner.RunAsync(request, cancellationToken);
			};
		}

		_ = services.AddSingleton(launcher);
		_ = services.AddWorkflowWorker(builder => builder.AddPowerShellSteps(serviceKey));
		_ = services.Configure<PowerShellStepOptions>(serviceKey ?? Microsoft.Extensions.Options.Options.DefaultName, options =>
		{
			options.PwshPath = pwshPath ?? Path.Join(_temporary.FullName, "pwsh");
			options.ScriptRoot = Root;
			options.AllowedHosts.Add("linux.example.test");
			options.AllowedHosts.Add("win.example.test");
			PowerShellScriptOptions say = new() { File = "say.ps1", AllowLocal = true };
			say.Parameters.Add("Name");
			say.SecretParameters["ApiToken"] = "secret:config:Tokens:Api";
			say.AllowedTargets.Add("linux");
			say.AllowedTargets.Add("windows");
			options.Scripts["say"] = say;
			configure?.Invoke(options, this);
		});
		_provider = services.BuildServiceProvider();
		Steps = _provider.GetRequiredKeyedService<IPowerShellSteps>(serviceKey);
		StepName = serviceKey is null ? "PowerShell/Invoke" : $"{serviceKey}/PowerShell/Invoke";
	}

	public IPowerShellSteps Steps { get; }

	public string StepName { get; }

	public IServiceProvider Services => _provider;

	public string Root { get; }

	public string Outside { get; }

	public string KeyFile { get; }

	public string KnownHosts { get; }

	public RecordingLogger Log { get; } = new();

	/// <summary>Gets what was started; a refused request leaves it empty.</summary>
	public ConcurrentQueue<ProcessRunRequest> Started { get; } = new();

	public static string Write(string path, string text)
	{
		File.WriteAllText(path, text);
		return path;
	}

	public static Dictionary<string, JsonElement> Arguments(params (string Name, object? Value)[] values)
		=> values.ToDictionary(static value => value.Name, static value => JsonSerializer.SerializeToElement(value.Value), StringComparer.Ordinal);

	/// <summary>Adds a script file and its options.</summary>
	public PowerShellScriptOptions AddScript(PowerShellStepOptions options, string name, string text, params string[] parameters)
	{
		_ = Write(Path.Join(Root, name + ".ps1"), text);
		PowerShellScriptOptions script = new() { File = name + ".ps1", AllowLocal = true };
		foreach (string parameter in parameters)
		{
			script.Parameters.Add(parameter);
		}

		options.Scripts[name] = script;
		return script;
	}

	/// <summary>Answers as the wrapper would, with the marker of the input.</summary>
	public static ProcessRunResult Report(
		ProcessRunRequest request, string status, string output = "", string errors = "", int exitCode = 0, bool cut = false, bool failed = false)
	{
		using JsonDocument input = JsonDocument.Parse(request.StandardInput!);
		string marker = input.RootElement.GetProperty("marker").GetString()!;
		string line = string.Join('|', marker, status, exitCode, cut ? 1 : 0, cut ? 1 : 0, failed ? 1 : 0,
			Convert.ToBase64String(Encoding.UTF8.GetBytes(output)), Convert.ToBase64String(Encoding.UTF8.GetBytes(errors)), "end");
		return new ProcessRunResult(0, $"noise\n{line}\n", string.Empty, false, false, ProcessStop.None, TimeSpan.Zero);
	}

	public Task<PowerShellInvokeResultV1> InvokeAsync(PowerShellInvokeRequestV1 request)
		=> Steps.InvokeV1Async(
			request,
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "instance" }, StepName = StepName },
			TestContext.Current.CancellationToken);

	public void Dispose()
	{
		_provider.Dispose();
		_temporary.Delete(recursive: true);
	}
}

/// <summary>Keeps what the step logs.</summary>
internal sealed class RecordingLogger : ILogger<PowerShellSteps>
{
	public ConcurrentQueue<string> Entries { get; } = new();

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		=> Entries.Enqueue($"{formatter(state, exception)} {exception}");
}
