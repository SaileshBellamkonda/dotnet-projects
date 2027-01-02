// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text.Json;
using System.Text.RegularExpressions;

using GoldBull.Utils.Files;

namespace GoldBull.Workflow.Steps.Terraform.Internal;

/// <summary>Plans, applies and reads configured workspaces.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection registration.")]
internal sealed partial class TerraformSteps(
	IConnectionSecrets secrets,
	TerraformProcess process,
	TerraformStepOptions options,
	string optionsName,
	TimeProvider clock,
	ILogger<TerraformSteps>? logger = null,
	IMeterFactory? meterFactory = null) : ITerraformSteps
{
	/// <summary>How a secret reference begins.</summary>
	public const string SECRET_MARKER = "secret:";

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc/>
	public Task<TerraformPlanResultV1> PlanV1Async(TerraformPlanRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Terraform/Plan", "step.terraform_plan", () => PlanAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<TerraformApplyResultV1> ApplyV1Async(TerraformApplyRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Terraform/Apply", "step.terraform_apply", () => ApplyAsync(request, context, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<TerraformOutputResultV1> OutputV1Async(TerraformOutputRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return GuardAsync("Terraform/Output", "step.terraform_output", () => OutputAsync(request, cancellationToken), cancellationToken);
	}

	private static StepFailureException Refuse(string message) => new(message, (FailureDetails?)null);

	// A refusal that stays the same on every attempt
	private static StepFailureException Deny(string message) => new(message, new FailureDetails(typeof(StepFailureException).FullName!, message, isNonRetriable: true));

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure becomes a StepFailureException that holds no secret.")]
	private async Task<T> GuardAsync<T>(string step, string meter, Func<Task<T>> run, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>(meter + ".active");
		_meter.CreateCounter<long>(meter + ".runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>(meter + ".failures").Add(1);

			// Another message could repeat a value or a path, so only the type goes on
			StepFailureException failure = exception switch
			{
				StepFailureException refused => refused,
				// Written by this library or by the connections, which name no value
				ConnectionException
				{
					Reason: ConnectionFailureReason.UnknownConnection or ConnectionFailureReason.StepNotAllowed or ConnectionFailureReason.UnknownAuthentication
						or ConnectionFailureReason.RequestRefused or ConnectionFailureReason.AddressBlocked
				} => Deny(exception.Message),
				ConnectionException => Refuse(exception.Message),
				InvalidOperationException => Deny(exception.Message),
				ConfinedPathException => Deny("The directory of the workspace is not below WorkspaceRoot."),
				_ => Refuse($"{step} failed with {exception.GetType().Name}."),
			};
			if (logger is not null)
			{
				LogFailedStep(logger, step, failure.Message);
			}

			throw failure;
		}
		finally
		{
			active.Add(-1);
		}
	}

	private (TerraformWorkspaceOptions Workspace, string Directory) FindWorkspace(string? name)
	{
		if (name is null || !options.Workspaces.TryGetValue(name, out TerraformWorkspaceOptions? workspace))
		{
			throw Deny("The request names no configured workspace.");
		}

		if (string.IsNullOrWhiteSpace(options.BinaryPath))
		{
			throw Deny("TerraformStepOptions.BinaryPath is not set.");
		}

		if (string.IsNullOrWhiteSpace(options.WorkspaceRoot))
		{
			throw Deny("TerraformStepOptions.WorkspaceRoot is not set.");
		}

		ConfinedPathResolver resolver = new([options.WorkspaceRoot]);
		string directory = resolver.Resolve(Path.Combine(Path.GetFullPath(options.WorkspaceRoot), workspace.Directory), ConfinedPathIntent.Read);
		return System.IO.Directory.Exists(directory)
			? (workspace, directory)
			: throw Deny($"The directory of the workspace '{name}' does not exist.");
	}

	private string PlanDirectory()
		=> string.IsNullOrWhiteSpace(options.PlanDirectory) ? throw Deny("TerraformStepOptions.PlanDirectory is not set.") : options.PlanDirectory;

	private async Task<Dictionary<string, string>> ReadSecretsAsync(TerraformWorkspaceOptions workspace, CancellationToken cancellationToken)
	{
		Dictionary<string, string> values = new(StringComparer.Ordinal);
		foreach ((string variable, string reference) in workspace.SecretVariables)
		{
			// The resolver reads settings of a connection, so the reference is given to it as one
			ConnectionDefinition holder = new()
			{
				Name = "terraform-options",
				Type = "terraform",
				Settings = new Dictionary<string, string> { ["Value"] = reference },
			};
			values[variable] = await secrets.ReadAsync(holder, "Value", cancellationToken).ConfigureAwait(false)
				?? throw Deny("A secret variable could not be read.");
		}

		return values;
	}

	private async Task<TerraformOutputResultV1> OutputAsync(TerraformOutputRequestV1 request, CancellationToken cancellationToken)
	{
		(TerraformWorkspaceOptions workspace, string directory) = FindWorkspace(request.Workspace);
		TerraformRedaction redaction = new((await ReadSecretsAsync(workspace, cancellationToken).ConfigureAwait(false)).Values);

		await InitAsync(directory, cancellationToken).ConfigureAwait(false);
		using JsonDocument document = ParseOutputs(await ReadJsonAsync("output", ["output", "-json", "-no-color"], directory, cancellationToken).ConfigureAwait(false));

		Dictionary<string, JsonElement> outputs = new(StringComparer.Ordinal);
		long length = 0;
		bool truncated = false;
		foreach (JsonProperty output in document.RootElement.EnumerateObject())
		{
			if (output.Value.ValueKind != JsonValueKind.Object || !output.Value.TryGetProperty("value", out JsonElement value))
			{
				throw Refuse("The outputs cannot be read.");
			}

			// Only an output that says it is not sensitive goes on
			if (!output.Value.TryGetProperty("sensitive", out JsonElement sensitive) || sensitive.ValueKind != JsonValueKind.False)
			{
				continue;
			}

			MemoryStream stream = new();
			await using (stream.ConfigureAwait(false))
			{
				Utf8JsonWriter writer = new(stream);
				await using (writer.ConfigureAwait(false))
				{
					redaction.Write(writer, value);
				}

				using JsonDocument redacted = JsonDocument.Parse(stream.ToArray());
				string name = redaction.Apply(output.Name);
				length += name.Length + redacted.RootElement.GetRawText().Length;
				if (length > options.MaxOutputLength)
				{
					truncated = true;
					continue;
				}

				outputs[name] = redacted.RootElement.Clone();
			}
		}

		return new TerraformOutputResultV1(outputs, truncated);
	}

	private static JsonDocument ParseOutputs(ReadOnlyMemory<byte> json)
	{
		try
		{
			JsonDocument document = JsonDocument.Parse(json);
			if (document.RootElement.ValueKind == JsonValueKind.Object)
			{
				return document;
			}

			document.Dispose();
		}
		catch (JsonException)
		{
			// Refused below, without the text
		}

		throw Refuse("The outputs cannot be read.");
	}

	[LoggerMessage(EventId = 2601, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);

	[LoggerMessage(EventId = 2602, Level = LogLevel.Warning,
		Message = "Terraform/Apply of workspace {Workspace} was cancelled. If the program did not stop within the grace period it was killed, and the state may be locked and incomplete.")]
	private static partial void LogCancelledApply(ILogger logger, string workspace);

	[GeneratedRegex(@"^[0-9a-f]{32}\z", RegexOptions.CultureInvariant)]
	private static partial Regex PlanIdPattern();

	[GeneratedRegex(@"^[0-9A-Fa-f]{64}\z", RegexOptions.CultureInvariant)]
	private static partial Regex HashPattern();
}
