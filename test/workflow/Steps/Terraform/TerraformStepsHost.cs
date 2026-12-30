// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>The Terraform steps as a host registers them, over a fake program that answers as the documented commands do.</summary>
internal sealed class TerraformStepsHost : IDisposable
{
	public const string TOKEN = "tok-5b9e02c7a1f4";

	private readonly DirectoryInfo _temporary = Directory.CreateTempSubdirectory("tf-steps-");
	private readonly ServiceProvider _provider;
	private readonly string? _serviceKey;

	public TerraformStepsHost(
		Action<TerraformStepOptions, TerraformStepsHost>? configure = null,
		TimeProvider? clock = null,
		bool realProcess = false,
		string? serviceKey = null)
	{
		Root = Directory.CreateDirectory(Path.Join(_temporary.FullName, "configurations")).FullName;
		Outside = Directory.CreateDirectory(Path.Join(_temporary.FullName, "outside")).FullName;
		Workspace = Directory.CreateDirectory(Path.Join(Root, "network")).FullName;
		_ = Directory.CreateDirectory(Path.Join(Root, "other"));
		Plans = Path.Join(_temporary.FullName, "plans");

		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["Tokens:Api"] = TOKEN })
			.Build();

		TerraformProcess process = new();
		if (!realProcess)
		{
			process.RunProgram = async (request, cancellationToken) =>
			{
				Started.Enqueue(request);
				return await AnswerAsync(request, cancellationToken).ConfigureAwait(false);
			};
		}

		ServiceCollection services = [];
		_ = services.AddSingleton(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddSingleton<ILogger<TerraformSteps>>(Log);
		_ = services.AddSingleton(process);
		if (clock is not null)
		{
			_ = services.AddSingleton(clock);
		}

		_ = services.AddWorkflowWorker(builder => builder.AddTerraformSteps(serviceKey));
		_ = services.Configure<TerraformStepOptions>(serviceKey ?? Microsoft.Extensions.Options.Options.DefaultName, options =>
		{
			options.BinaryPath = Path.Join(_temporary.FullName, "tofu");
			options.WorkspaceRoot = Root;
			options.PlanDirectory = Plans;
			options.AllowApply = true;
			TerraformWorkspaceOptions network = new() { Directory = "network" };
			network.SecretVariables["api_token"] = "secret:config:Tokens:Api";
			options.Workspaces["network"] = network;
			options.Workspaces["other"] = new TerraformWorkspaceOptions { Directory = "other" };
			configure?.Invoke(options, this);
		});
		_provider = services.BuildServiceProvider();
		_serviceKey = serviceKey;
	}

	// Resolved when used, so that a test of options that fail can still dispose the host
	public ITerraformSteps Steps => _provider.GetRequiredKeyedService<ITerraformSteps>(_serviceKey);

	public IServiceProvider Services => _provider;

	public string Root { get; }

	public string Outside { get; }

	public string Workspace { get; }

	public string Plans { get; }

	public RecordingLogger Log { get; } = new();

	/// <summary>Gets what was started; a refused request leaves it empty.</summary>
	public ConcurrentQueue<ProcessRunRequest> Started { get; } = new();

	/// <summary>Gets the commands that were started, by their first argument.</summary>
	public IEnumerable<string> Commands => Started.Select(static request => request.Arguments[0]);

	/// <summary>Gets or sets the JSON that <c>show</c> writes.</summary>
	public string PlanJson { get; set; } = """{"format_version":"1.2","resource_changes":[{"address":"null_resource.a","change":{"actions":["create"]}}]}""";

	public string OutputJson { get; set; } = "{}";

	public string ApplyOutput { get; set; } = "Apply complete!";

	public int PlanExitCode { get; set; } = 2;

	public int InitExitCode { get; set; }

	public ProcessRunResult? ApplyResult { get; set; }

	/// <summary>Gets or sets what every program writes to its error stream.</summary>
	public string ErrorText { get; set; } = string.Empty;

	/// <summary>Gets or sets what is looked at while a program runs.</summary>
	public Func<ProcessRunRequest, CancellationToken, Task>? Running { get; set; }

	public static Dictionary<string, JsonElement> Arguments(params (string Name, object? Value)[] values)
		=> values.ToDictionary(static value => value.Name, static value => JsonSerializer.SerializeToElement(value.Value), StringComparer.Ordinal);

	/// <summary>The context the engine would supply for a step of the instance.</summary>
	public static StepRunContext Instance(string id) => new() { Instance = new WorkflowInstanceId { InstanceId = id, ExecutionId = Guid.NewGuid().ToString("N") } };

	public Task<TerraformPlanResultV1> PlanAsync(TerraformPlanRequestV1? request = null, StepRunContext? context = null)
		=> Steps.PlanV1Async(request ?? new TerraformPlanRequestV1("network"), context, TestContext.Current.CancellationToken);

	public Task<TerraformApplyResultV1> ApplyAsync(TerraformPlanResultV1 plan, string workspace = "network", StepRunContext? context = null)
		=> Steps.ApplyV1Async(new TerraformApplyRequestV1(workspace, plan.PlanId, plan.PlanSha256), context, TestContext.Current.CancellationToken);

	public Task<TerraformOutputResultV1> OutputAsync()
		=> Steps.OutputV1Async(new TerraformOutputRequestV1("network"), TestContext.Current.CancellationToken);

	public string[] PlanFiles() => Directory.Exists(Plans) ? Directory.GetFiles(Plans) : [];

	public void Dispose()
	{
		_provider.Dispose();
		_temporary.Delete(recursive: true);
	}

	private async Task<ProcessRunResult> AnswerAsync(ProcessRunRequest request, CancellationToken cancellationToken)
	{
		if (Running is not null)
		{
			await Running(request, cancellationToken).ConfigureAwait(false);
		}

		string command = request.Arguments[0];
		switch (command)
		{
			case "init":
				return Result(InitExitCode);
			case "plan":
				string plan = request.Arguments.Single(static argument => argument.StartsWith("-out=", StringComparison.Ordinal))[5..];
				await File.WriteAllTextAsync(plan, "plan " + Guid.NewGuid(), cancellationToken).ConfigureAwait(false);
				return Result(PlanExitCode);
			case "apply":
				await WriteAsync(request, ApplyOutput, cancellationToken).ConfigureAwait(false);
				return ApplyResult ?? Result(0);
			default:
				bool truncated = await WriteAsync(request, command == "show" ? PlanJson : OutputJson, cancellationToken).ConfigureAwait(false);
				return Result(0) with { Truncated = truncated };
		}
	}

	private static async Task<bool> WriteAsync(ProcessRunRequest request, string text, CancellationToken cancellationToken)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(text);
		int kept = (int)Math.Min(bytes.Length, request.MaxStandardOutputBytes);
		await request.StandardOutputTarget!.WriteAsync(bytes.AsMemory(0, kept), cancellationToken).ConfigureAwait(false);
		return kept < bytes.Length;
	}

	private ProcessRunResult Result(int exitCode) => new(exitCode, string.Empty, ErrorText, false, false, ProcessStop.None, TimeSpan.Zero);
}

/// <summary>Keeps what the steps log.</summary>
internal sealed class RecordingLogger : ILogger<TerraformSteps>
{
	public ConcurrentQueue<string> Entries { get; } = new();

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		=> Entries.Enqueue($"{formatter(state, exception)} {exception}");
}

/// <summary>A clock that a test moves.</summary>
internal sealed class MovedClock : TimeProvider
{
	public TimeSpan Offset { get; set; }

	public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
}
