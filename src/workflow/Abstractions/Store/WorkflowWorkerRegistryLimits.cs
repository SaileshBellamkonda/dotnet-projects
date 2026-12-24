// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// What the worker registry accepts, and how a worker makes its registration fit.
/// </summary>
/// <remarks>
/// Shared by the worker that registers, every <see cref="IWorkflowWorkerRegistry"/> and the host that takes
/// registrations over HTTP, so that all of them draw the line in the same place.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowWorkerRegistryLimits
{
	/// <summary>How many heartbeat intervals a worker may be silent before it counts as stale.</summary>
	public const int STALE_AFTER_INTERVALS = 3;

	/// <summary>The most characters a worker id has.</summary>
	public const int MAX_WORKER_ID_LENGTH = 255;

	/// <summary>The most definitions one worker registers.</summary>
	public const int MAX_DEFINITIONS = 1000;

	/// <summary>The most steps one worker registers.</summary>
	public const int MAX_STEPS = 1000;

	/// <summary>The most characters the name or version of a definition or step has.</summary>
	public const int MAX_NAME_LENGTH = 255;

	/// <summary>The most characters the label of a definition or step has.</summary>
	public const int MAX_LABEL_LENGTH = 100;

	/// <summary>The most characters the description of a definition or step has.</summary>
	public const int MAX_DESCRIPTION_LENGTH = 1000;

	/// <summary>The most UTF-8 bytes one input or output schema has.</summary>
	public const int MAX_INPUT_SCHEMA_BYTES = 64 * 1024;

	/// <summary>The most UTF-8 bytes the input schemas of one worker have together.</summary>
	public const int MAX_TOTAL_INPUT_SCHEMA_BYTES = 1024 * 1024;

	/// <summary>The most UTF-8 bytes the output schemas of the definitions of one worker have together.</summary>
	public const int MAX_TOTAL_OUTPUT_SCHEMA_BYTES = 1024 * 1024;

	/// <summary>The most UTF-8 bytes the input and output schemas of the steps of one worker have together.</summary>
	public const int MAX_TOTAL_STEP_SCHEMA_BYTES = 2 * 1024 * 1024;

	/// <summary>The most bytes a registration takes when sent over HTTP.</summary>
	public const int MAX_REQUEST_BYTES = 8 * 1024 * 1024;

	/// <summary>The deepest an input schema nests, which leaves room for whatever wraps it when it is sent on.</summary>
	private const int MAX_INPUT_SCHEMA_DEPTH = 48;

	/// <summary>Gets the longest heartbeat interval a worker may declare.</summary>
	public static TimeSpan MaxHeartbeatInterval { get; } = TimeSpan.FromDays(1);

	/// <summary>Says what is wrong with a registration.</summary>
	/// <param name="registration">The registration as received.</param>
	/// <returns>What is wrong, or <see langword="null"/> when the registration can be kept.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="registration"/> is <see langword="null"/>.</exception>
	public static string? Validate(WorkflowWorkerRegistration registration)
	{
		ArgumentNullException.ThrowIfNull(registration);

		if (!IsValidWorkerId(registration.WorkerId))
		{
			return $"A worker id needs from 1 to {MAX_WORKER_ID_LENGTH} characters, none of them a control character.";
		}

		if (registration.HeartbeatInterval <= TimeSpan.Zero || registration.HeartbeatInterval > MaxHeartbeatInterval)
		{
			return $"A heartbeat interval is greater than zero and at most {MaxHeartbeatInterval}.";
		}

		if (registration.Definitions is not { Count: <= MAX_DEFINITIONS } definitions)
		{
			return $"A worker registers a list of at most {MAX_DEFINITIONS} definitions.";
		}

		long schemaBytes = 0;
		foreach (WorkflowDefinitionDescriptor definition in definitions)
		{
			if (definition is null || !HasValidIdentity(definition))
			{
				return $"A definition needs a known kind, and a name and version of at most {MAX_NAME_LENGTH} characters, none of them a control character.";
			}

			if (definition.InputSchema is not { } schema)
			{
				continue;
			}

			if (!IsValidInputSchema(schema))
			{
				return $"The input schema of '{definition.Name}' is not a JSON Schema document of at most {MAX_INPUT_SCHEMA_BYTES} bytes.";
			}

			schemaBytes += Encoding.UTF8.GetByteCount(schema);
		}

		return schemaBytes > MAX_TOTAL_INPUT_SCHEMA_BYTES
			? $"The input schemas of one worker take at most {MAX_TOTAL_INPUT_SCHEMA_BYTES} bytes together."
			: null;
	}

	/// <summary>Determines whether a text can be a worker id.</summary>
	/// <param name="workerId">The text.</param>
	/// <returns><see langword="true"/> when it is not blank, short enough and free of control characters.</returns>
	public static bool IsValidWorkerId(string? workerId)
		=> !string.IsNullOrWhiteSpace(workerId) && workerId.Length <= MAX_WORKER_ID_LENGTH && !workerId.Any(char.IsControl);

	/// <summary>Determines whether a text can be kept as an input schema.</summary>
	/// <param name="schema">The text.</param>
	/// <returns>
	/// <see langword="true"/> when it is a JSON object or boolean, as a JSON Schema is, of at most
	/// <see cref="MAX_INPUT_SCHEMA_BYTES"/> bytes and not nested too deeply.
	/// </returns>
	public static bool IsValidInputSchema([NotNullWhen(true)] string? schema)
	{
		if (string.IsNullOrWhiteSpace(schema) || Encoding.UTF8.GetByteCount(schema) > MAX_INPUT_SCHEMA_BYTES)
		{
			return false;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(schema, new JsonDocumentOptions { MaxDepth = MAX_INPUT_SCHEMA_DEPTH });
			return document.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False;
		}
		catch (JsonException)
		{
			return false;
		}
	}

	/// <summary>Makes the definitions of a registration fit what a registry accepts.</summary>
	/// <param name="registration">The registration as the worker built it.</param>
	/// <returns>
	/// The registration without the definitions whose name or version cannot be kept and without those beyond
	/// <see cref="MAX_DEFINITIONS"/>, and with each input schema that cannot be kept, or that would exceed
	/// <see cref="MAX_TOTAL_INPUT_SCHEMA_BYTES"/>, left out.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="registration"/> is <see langword="null"/>.</exception>
	/// <remarks>The worker id and the heartbeat interval are configuration, and are left as they are.</remarks>
	public static WorkflowWorkerRegistration Fit(WorkflowWorkerRegistration registration)
	{
		ArgumentNullException.ThrowIfNull(registration);

		List<WorkflowDefinitionDescriptor> fitted = [];
		long schemaBytes = 0;
		foreach (WorkflowDefinitionDescriptor definition in registration.Definitions.Where(HasValidIdentity).Take(MAX_DEFINITIONS))
		{
			string? schema = IsValidInputSchema(definition.InputSchema) ? definition.InputSchema : null;
			if (schema is not null)
			{
				int bytes = Encoding.UTF8.GetByteCount(schema);
				if (schemaBytes + bytes > MAX_TOTAL_INPUT_SCHEMA_BYTES)
				{
					schema = null;
				}
				else
				{
					schemaBytes += bytes;
				}
			}

			fitted.Add(definition with { InputSchema = schema });
		}

		return registration with { Definitions = fitted };
	}

	/// <summary>Fits a registration into a serialized size other than <see cref="MAX_REQUEST_BYTES"/>.</summary>
	internal static WorkflowWorkerRegistration Fit(WorkflowWorkerRegistration registration, int maxBytes) => Fit(registration);

	/// <summary>Determines whether a definition's kind, name and version can be kept.</summary>
	private static bool HasValidIdentity(WorkflowDefinitionDescriptor definition)
		=> Enum.IsDefined(definition.Kind)
			&& !string.IsNullOrWhiteSpace(definition.Name)
			&& definition.Name.Length <= MAX_NAME_LENGTH
			&& !definition.Name.Any(char.IsControl)
			&& (definition.Version is not { } version || (version.Length <= MAX_NAME_LENGTH && !version.Any(char.IsControl)));
}
