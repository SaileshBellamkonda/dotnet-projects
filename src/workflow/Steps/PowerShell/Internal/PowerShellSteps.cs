// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text.Json;

using GoldBull.Utils.Files;

namespace GoldBull.Workflow.Steps.PowerShell.Internal;

/// <summary>Runs configured scripts.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection registration.")]
internal sealed partial class PowerShellSteps(
	IConnectionSource connections,
	IConnectionSecrets secrets,
	IConnectionRedactor redactor,
	PowerShellTargetReader targets,
	PowerShellLauncher launcher,
	PowerShellStepOptions options,
	ILogger<PowerShellSteps>? logger = null,
	IMeterFactory? meterFactory = null) : IPowerShellSteps
{
	/// <summary>The start of the step name, which owns the connection types.</summary>
	public const string STEP_PREFIX = "PowerShell/";

	/// <summary>How a secret reference begins.</summary>
	public const string SECRET_MARKER = "secret:";

	private const string STEP = "PowerShell/Invoke";

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure becomes a StepFailureException that holds no secret.")]
	public async Task<PowerShellInvokeResultV1> InvokeV1Async(
		PowerShellInvokeRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>("step.powershell_invoke.active");
		_meter.CreateCounter<long>("step.powershell_invoke.runs").Add(1);
		active.Add(1);
		try
		{
			return await RunAsync(request, context?.StepName, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>("step.powershell_invoke.failures").Add(1);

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
				ConfinedPathException => Deny($"The file of the script '{request.Script}' is not a file below ScriptRoot."),
				_ => Refuse($"{STEP} failed with {exception.GetType().Name}."),
			};
			if (logger is not null)
			{
				LogFailedStep(logger, STEP, failure.Message);
			}

			throw failure;
		}
		finally
		{
			active.Add(-1);
		}
	}

	private static StepFailureException Refuse(string message) => new(message, (FailureDetails?)null);

	// A refusal that stays the same on every attempt
	private static StepFailureException Deny(string message) => new(message, new FailureDetails(typeof(StepFailureException).FullName!, message, isNonRetriable: true));

	// Everything is checked before the program starts, and no secret is read before the request passed
	private async Task<PowerShellInvokeResultV1> RunAsync(PowerShellInvokeRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		(string name, PowerShellScriptOptions script) = FindScript(request.Script);
		IReadOnlyDictionary<string, JsonElement> parameters = CheckParameters(name, script, request.Parameters);
		TimeSpan timeout = CheckTimeout(request.Timeout);
		if (request.IdempotencyKey is { } key && (string.IsNullOrWhiteSpace(key) || key.Any(char.IsControl)))
		{
			throw Deny("IdempotencyKey must not be blank or hold a control character.");
		}

		string path = CheckScriptFile(name, script);
		if (string.IsNullOrWhiteSpace(options.PwshPath))
		{
			throw Deny("PowerShellStepOptions.PwshPath is not set.");
		}

		ConnectionDefinition? connection = null;
		PowerShellTarget? target = null;
		if (request.Target is null)
		{
			if (!script.AllowLocal)
			{
				throw Deny($"The script '{name}' does not run on the worker: AllowLocal is not set.");
			}
		}
		else
		{
			if (!script.AllowedTargets.Contains(request.Target, StringComparer.Ordinal))
			{
				throw Deny($"The script '{name}' does not allow this target.");
			}

			connection = await connections.GetForStepAsync(request.Target, stepName, cancellationToken).ConfigureAwait(false);
			target = await targets.ReadAsync(connection, options.AllowedHosts, cancellationToken).ConfigureAwait(false);
		}

		Dictionary<string, string> secretValues = await ReadSecretsAsync(script, cancellationToken).ConfigureAwait(false);
		PowerShellRedaction redaction = new(secretValues.Values.Concat(target?.SecretForms ?? []));
		Func<string, string> more = static text => text;
		if (connection is not null)
		{
			IConnectionRedaction known = await redactor.CreateAsync(connection, sentRequest: null, cancellationToken).ConfigureAwait(false);
			more = known.Redact;
		}

		int maxLength = options.MaxOutputLength;
		PowerShellReport report = await launcher.RunAsync(
			options.PwshPath,
			writer => WriteInput(writer, path, parameters, secretValues, request.IdempotencyKey, target),
			Path.GetDirectoryName(path),
			timeout,
			(int)Math.Min(int.MaxValue / 16, (long)maxLength + redaction.LongestLength),
			cancellationToken).ConfigureAwait(false);

		(string output, bool outputCut) = redaction.Apply(report.Output, report.OutputCut, more, maxLength);
		(string errors, bool errorsCut) = redaction.Apply(report.Errors, report.ErrorsCut, more, maxLength);

		if (report.Status != "ok")
		{
			// The errors of a session can name the host, so only the kind goes into the failure
			throw Refuse(ConnectFailure(report.Status, request.Target));
		}

		if (request.FailOnError && (report.ExitCode != 0 || report.Failed))
		{
			// The errors stay out: they can hold what the step does not know to be a secret, and a failure is kept in the history
			throw Refuse(report.ExitCode != 0
				? $"The script '{name}' ended with exit code {report.ExitCode}."
				: $"The script '{name}' reported an error.");
		}

		return request.OmitOutput
			? new PowerShellInvokeResultV1(string.Empty, string.Empty, report.ExitCode, outputCut || errorsCut)
			: new PowerShellInvokeResultV1(output, errors, report.ExitCode, outputCut || errorsCut);
	}

	private static string ConnectFailure(string status, string? target) => status switch
	{
		"version" => $"The connection '{target}' needs pwsh 7.3 or later on the worker.",
		"hostkey" => $"The host key of the connection '{target}' was not accepted: it has to be in the KnownHostsFile.",
		"auth" => $"The sign-in of the connection '{target}' was refused.",
		"connect" => $"The session to the connection '{target}' could not be opened.",
		_ => $"The script could not be run on the connection '{target}'.",
	};

	private (string Name, PowerShellScriptOptions Script) FindScript(string? name)
		=> name is not null && options.Scripts.TryGetValue(name, out PowerShellScriptOptions? script)
			? (name, script)
			: throw Deny("The request names no configured script.");

	private static IReadOnlyDictionary<string, JsonElement> CheckParameters(
		string name, PowerShellScriptOptions script, IReadOnlyDictionary<string, JsonElement>? parameters)
	{
		if (parameters is null)
		{
			return new Dictionary<string, JsonElement>();
		}

		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		foreach (string parameter in parameters.Keys)
		{
			if (script.SecretParameters.ContainsKey(parameter))
			{
				throw Deny($"A parameter of the script '{name}' is secret and set by the host, so a request cannot pass it.");
			}

			// The name of the request is not quoted: it could hold a value
			if (!script.Parameters.Contains(parameter, StringComparer.OrdinalIgnoreCase))
			{
				throw Deny($"The script '{name}' declares no parameter of a name that the request passes.");
			}

			if (!seen.Add(parameter))
			{
				throw Deny($"The request passes a parameter of the script '{name}' twice.");
			}
		}

		return parameters;
	}

	private TimeSpan CheckTimeout(TimeSpan? requested)
	{
		TimeSpan timeout = requested ?? options.DefaultTimeout;
		return timeout > TimeSpan.Zero && timeout <= options.MaxTimeout
			? timeout
			: throw Deny($"Timeout must be greater than zero and at most {options.MaxTimeout}.");
	}

	private string CheckScriptFile(string name, PowerShellScriptOptions script)
	{
		if (string.IsNullOrWhiteSpace(options.ScriptRoot))
		{
			throw Deny("PowerShellStepOptions.ScriptRoot is not set.");
		}

		ConfinedPathResolver resolver = new([options.ScriptRoot]);
		string path = resolver.Resolve(Path.Combine(Path.GetFullPath(options.ScriptRoot), script.File), ConfinedPathIntent.Read);
		return path.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) && File.Exists(path)
			? path
			: throw Deny($"The file of the script '{name}' is not a .ps1 file that exists.");
	}

	private async Task<Dictionary<string, string>> ReadSecretsAsync(PowerShellScriptOptions script, CancellationToken cancellationToken)
	{
		Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
		foreach ((string parameter, string reference) in script.SecretParameters)
		{
			// The resolver reads settings of a connection, so the reference is given to it as one
			ConnectionDefinition holder = new()
			{
				Name = "powershell-options",
				Type = "powershell",
				Settings = new Dictionary<string, string> { ["Value"] = reference },
			};
			values[parameter] = await secrets.ReadAsync(holder, "Value", cancellationToken).ConfigureAwait(false)
				?? throw Deny("A secret parameter could not be read.");
		}

		return values;
	}

	private static void WriteInput(
		Utf8JsonWriter writer,
		string path,
		IReadOnlyDictionary<string, JsonElement> parameters,
		Dictionary<string, string> secretValues,
		string? idempotencyKey,
		PowerShellTarget? target)
	{
		writer.WriteString("script", path);
		writer.WriteString("idempotencyKey", idempotencyKey);
		writer.WriteStartObject("parameters");
		foreach ((string name, JsonElement value) in parameters)
		{
			writer.WritePropertyName(name);
			if (value.ValueKind == JsonValueKind.Undefined)
			{
				writer.WriteNullValue();
			}
			else
			{
				value.WriteTo(writer);
			}
		}

		foreach ((string name, string value) in secretValues)
		{
			writer.WriteString(name, value);
		}

		writer.WriteEndObject();
		PowerShellTargetInput.Write(writer, target);
	}

	[LoggerMessage(EventId = 2501, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);
}
