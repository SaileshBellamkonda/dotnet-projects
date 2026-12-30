// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.Metrics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using Docker.DotNet;
using Docker.DotNet.Models;

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>Runs one container of an allowed image and removes it.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection registration.")]
internal sealed partial class ContainerSteps(
	ContainerEngines engines,
	IConnectionSecrets secrets,
	ContainerStepOptions options,
	string optionsName,
	TimeProvider clock,
	ILogger<ContainerSteps>? logger = null,
	IMeterFactory? meterFactory = null) : IContainerSteps
{
	public const string SECRET_MARKER = "secret:";
	public const string RUN_LABEL = "goldbull.container-run";

	private const string SPEC_LABEL = RUN_LABEL + ".spec";
	private const string STEP = "Container/Run";
	private const int MAX_KEY_LENGTH = 256;
	private const int MAX_SERVER_TEXT = 200;

	// Calls that must end also when the step is cancelled: the creation, whose container would be left otherwise, and the removal
	private static readonly TimeSpan _cleanupTimeout = TimeSpan.FromSeconds(60);

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	public static bool IsVariable(string name) => Variable().IsMatch(name);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure becomes a StepFailureException that holds no secret.")]
	public async Task<ContainerRunResultV1> RunV1Async(
		ContainerRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>("step.container_run.active");
		_meter.CreateCounter<long>("step.container_run.runs").Add(1);
		active.Add(1);
		ContainerRedaction redaction = new([]);
		try
		{
			(ContainerImageOptions image, TimeSpan timeout) = Check(request);
			Dictionary<string, string> values = await ReadSecretsAsync(image, cancellationToken).ConfigureAwait(false);
			redaction = new ContainerRedaction(values.Values);
			return await RunAsync(request, image, values, timeout, redaction, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>("step.container_run.failures").Add(1);
			StepFailureException failure = exception switch
			{
				StepFailureException refused => refused,
				DockerImageNotFoundException => Refuse("The image is not on the engine; the step does not pull images."),
				// The message of the engine can repeat what was sent to it
				DockerApiException api => Refuse($"The container engine refused the call: {Shorten(redaction.Apply(api.Message))}"),
				ConnectionException => Refuse("A secret of the image could not be read."),
				_ => Refuse($"The container engine could not be used: {exception.GetType().Name}."),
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

	// Redacted before it is cut, so that no half of a secret is left
	private static string Shorten(string text) => text.Length <= MAX_SERVER_TEXT ? text : text[..MAX_SERVER_TEXT];

	// Everything of the request is judged here, so that a refused request reaches no engine
	private (ContainerImageOptions Image, TimeSpan Timeout) Check(ContainerRunRequestV1 request)
	{
		ContainerImageOptions image = (request.Image is not null && ImageReference.IsImage(request.Image)
				? options.AllowedImages.FirstOrDefault(entry => ImageReference.Matches(request.Image, entry.Image))
				: null)
			?? throw Refuse("The image is not in ContainerStepOptions.AllowedImages.");

		if (string.IsNullOrWhiteSpace(request.Key) || request.Key.Length > MAX_KEY_LENGTH)
		{
			throw Refuse("The request needs a key of at most 256 characters.");
		}

		if (request.Command is { } command && command.Any(static argument => argument is null || argument.Contains('\0', StringComparison.Ordinal)))
		{
			throw Refuse("An argument of the command is missing or holds a null character.");
		}

		foreach ((string name, string value) in request.Environment ?? new Dictionary<string, string>())
		{
			// Neither is quoted: a value could stand in the name
			if (!IsVariable(name) || value is null || value.Contains('\0', StringComparison.Ordinal) || image.SecretEnvironment.ContainsKey(name))
			{
				throw Refuse("An environment variable of the request has no usable name or value, or is one the host fills.");
			}
		}

		// Who chooses what runs beside a secret can print it in any form
		if (image is { SecretEnvironment.Count: > 0, AllowRequestInput: false } && (request.Command is not null || request.Environment is { Count: > 0 }))
		{
			throw Refuse("An image with secrets takes no command and no environment unless its AllowRequestInput is set.");
		}

		TimeSpan timeout = request.Timeout ?? options.DefaultTimeout;
		return timeout > TimeSpan.Zero && timeout <= options.MaxTimeout
			? (image, timeout)
			: throw Refuse("The timeout is not above zero and at most ContainerStepOptions.MaxTimeout.");
	}

	private async Task<Dictionary<string, string>> ReadSecretsAsync(ContainerImageOptions image, CancellationToken cancellationToken)
	{
		Dictionary<string, string> values = new(StringComparer.Ordinal);
		foreach ((string variable, string reference) in image.SecretEnvironment)
		{
			// The resolver reads settings of a connection, so the reference is given to it as one
			ConnectionDefinition holder = new()
			{
				Name = "container-options",
				Type = "container",
				Settings = new Dictionary<string, string> { ["Value"] = reference },
			};
			values[variable] = await secrets.ReadAsync(holder, "Value", cancellationToken).ConfigureAwait(false)
				?? throw Refuse("A secret of the image could not be read.");
		}

		return values;
	}

	private async Task<ContainerRunResultV1> RunAsync(
		ContainerRunRequestV1 request,
		ContainerImageOptions image,
		Dictionary<string, string> values,
		TimeSpan timeout,
		ContainerRedaction redaction,
		CancellationToken cancellationToken)
	{
		string name = "gb-run-" + Hash(Encoding.UTF8.GetBytes(optionsName + "\n" + request.Key))[..40];
		string spec = Specification(request, image);

		using IContainerEngine engine = engines.Open(options.Endpoint);
		ContainerState? present = await engine.InspectAsync(name, cancellationToken).ConfigureAwait(false);
		string? id = null;
		if (present is null)
		{
			cancellationToken.ThrowIfCancellationRequested();
			using CancellationTokenSource creating = new(_cleanupTimeout, clock);
			id = await engine.CreateAsync(Describe(name, spec, request, values), creating.Token).ConfigureAwait(false);
		}

		bool created = id is not null;
		if (id is null)
		{
			present ??= await engine.InspectAsync(name, cancellationToken).ConfigureAwait(false)
				?? throw Refuse("The name of the run is taken and its container cannot be read.");
			if (!present.Labels.TryGetValue(SPEC_LABEL, out string? held) || held != spec)
			{
				// Neither its logs nor its removal: it is not the run that was asked for
				throw Refuse("The key was used for a run with another image, command or environment.");
			}

			id = present.Id;
		}

		try
		{
			using CancellationTokenSource limit = new(timeout, clock);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
			long exitCode;
			try
			{
				cancellationToken.ThrowIfCancellationRequested();
				if (created || present!.Status == "created")
				{
					await engine.StartAsync(id, either.Token).ConfigureAwait(false);
				}

				exitCode = await engine.WaitAsync(id, either.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
			{
				throw Refuse(string.Create(CultureInfo.InvariantCulture, $"The container did not end within {timeout.TotalSeconds} seconds and was stopped."));
			}

			if (request.OmitOutput)
			{
				return new ContainerRunResultV1(exitCode, string.Empty, false);
			}

			// Room for the characters asked for, at up to four bytes each, and for one secret at the cut
			ContainerLogs logs = await engine
				.ReadLogsAsync(id, (options.MaxLogLength * 4) + (redaction.LongestBytes * 2), cancellationToken)
				.ConfigureAwait(false);
			(string text, bool cut) = redaction.ApplyAndCut(Encoding.UTF8.GetString(logs.Tail), logs.Cut, options.MaxLogLength);
			return new ContainerRunResultV1(exitCode, text, cut);
		}
		finally
		{
			await RemoveAsync(engine, id, redaction).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A removal that fails must not hide the result or the failure of the run.")]
	private async Task RemoveAsync(IContainerEngine engine, string id, ContainerRedaction redaction)
	{
		try
		{
			using CancellationTokenSource limit = new(_cleanupTimeout, clock);
			await engine.RemoveAsync(id, limit.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			if (logger is not null)
			{
				LogLeftContainer(logger, id, Shorten(redaction.Apply(exception.Message)));
			}
		}
	}

	private CreateContainerParameters Describe(string name, string spec, ContainerRunRequestV1 request, Dictionary<string, string> values) => new()
	{
		Name = name,
		Image = request.Image,
		Cmd = request.Command is null ? null : [.. request.Command],
		Env =
		[
			.. (request.Environment ?? new Dictionary<string, string>()).Select(static pair => $"{pair.Key}={pair.Value}"),
			.. values.Select(static pair => $"{pair.Key}={pair.Value}"),
		],
		Labels = new Dictionary<string, string> { [RUN_LABEL] = "true", [SPEC_LABEL] = spec },
		HostConfig = new HostConfig
		{
			Privileged = false,
			CapDrop = ["ALL"],
			SecurityOpt = ["no-new-privileges"],
			NetworkMode = options.AllowNetwork ? "bridge" : "none",
			Memory = options.MemoryLimitBytes,
			MemorySwap = options.MemoryLimitBytes,
			NanoCPUs = options.NanoCpus,
			PidsLimit = options.PidsLimit,
			// Bounds the disk the logs take on the engine
			LogConfig = new LogConfig { Type = "json-file", Config = new Dictionary<string, string> { ["max-size"] = "10m", ["max-file"] = "1" } },
		},
	};

	// What makes a run the same run; the references of the secrets stand for their values
	private static string Specification(ContainerRunRequestV1 request, ContainerImageOptions image)
	{
		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer))
		{
			writer.WriteStartObject();
			writer.WriteString("image", request.Image);
			if (request.Command is not null)
			{
				writer.WriteStartArray("command");
				foreach (string argument in request.Command)
				{
					writer.WriteStringValue(argument);
				}

				writer.WriteEndArray();
			}

			Write(writer, "environment", request.Environment ?? new Dictionary<string, string>());
			Write(writer, "secrets", image.SecretEnvironment);
			writer.WriteEndObject();
		}

		return Hash(buffer.WrittenSpan);

		static void Write(Utf8JsonWriter writer, string name, IEnumerable<KeyValuePair<string, string>> pairs)
		{
			writer.WriteStartObject(name);
			foreach ((string key, string value) in pairs.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
			{
				writer.WriteString(key, value);
			}

			writer.WriteEndObject();
		}
	}

	private static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));

	[LoggerMessage(EventId = 2901, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);

	[LoggerMessage(EventId = 2902, Level = LogLevel.Warning, Message = "The container {Container} could not be removed: {Error}")]
	private static partial void LogLeftContainer(ILogger logger, string container, string error);

	[GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex Variable();
}
