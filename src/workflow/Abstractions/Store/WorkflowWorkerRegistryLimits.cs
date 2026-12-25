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

	/// <summary>The deepest a schema nests, which leaves room for whatever wraps it when it is sent on.</summary>
	private const int MAX_SCHEMA_DEPTH = 48;

	// What the serialized form adds to the texts of one entry, and of the registration: property names, punctuation and the values that are not texts.
	private const int ENTRY_OVERHEAD_BYTES = 200;

	private const int REGISTRATION_OVERHEAD_BYTES = 200;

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

		if (registration.Steps is not { Count: <= MAX_STEPS } steps)
		{
			return $"A worker registers a list of at most {MAX_STEPS} steps.";
		}

		return ValidateDefinitions(definitions) ?? ValidateSteps(steps);
	}

	/// <summary>Determines whether a text can be a worker id.</summary>
	/// <param name="workerId">The text.</param>
	/// <returns><see langword="true"/> when it is not blank, short enough and free of control characters.</returns>
	public static bool IsValidWorkerId(string? workerId)
		=> !string.IsNullOrWhiteSpace(workerId) && workerId.Length <= MAX_WORKER_ID_LENGTH && !workerId.Any(char.IsControl);

	/// <summary>Determines whether a text can be kept as an input or output schema.</summary>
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
			using JsonDocument document = JsonDocument.Parse(schema, new JsonDocumentOptions { MaxDepth = MAX_SCHEMA_DEPTH });
			return document.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False;
		}
		catch (JsonException)
		{
			return false;
		}
	}

	/// <summary>Makes the definitions and steps of a registration fit what a registry accepts.</summary>
	/// <param name="registration">The registration as the worker built it.</param>
	/// <returns>
	/// The registration without the definitions and steps whose name or version cannot be kept and without those beyond <see cref="MAX_DEFINITIONS"/> and
	/// <see cref="MAX_STEPS"/>. A schema, label or description that cannot be kept, or a schema beyond its total, is left out, and
	/// <c>ConnectionsMarked</c> is cleared where the input schema is. While the serialized registration, with every character escaped, would not stay below
	/// <see cref="MAX_REQUEST_BYTES"/>, descriptions are left out, then schemas, then entries, each time the steps before the definitions and the last first.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="registration"/> is <see langword="null"/>.</exception>
	/// <remarks>The worker id and the heartbeat interval are configuration, and are left as they are.</remarks>
	public static WorkflowWorkerRegistration Fit(WorkflowWorkerRegistration registration) => Fit(registration, MAX_REQUEST_BYTES);

	/// <summary>Fits a registration into a serialized size other than <see cref="MAX_REQUEST_BYTES"/>.</summary>
	internal static WorkflowWorkerRegistration Fit(WorkflowWorkerRegistration registration, int maxBytes)
	{
		ArgumentNullException.ThrowIfNull(registration);

		List<WorkflowDefinitionDescriptor> definitions = FitDefinitions(registration.Definitions);
		List<WorkflowStepDescriptor> steps = FitSteps(registration.Steps);

		long size = REGISTRATION_OVERHEAD_BYTES + EscapedBytes(registration.WorkerId) + definitions.Sum(SerializedBytes) + steps.Sum(SerializedBytes);

		size = Shrink(steps, size, maxBytes, static step => step with { Description = null }, SerializedBytes);
		size = Shrink(definitions, size, maxBytes, static definition => definition with { Description = null }, SerializedBytes);
		size = Shrink(steps, size, maxBytes, static step => step with { InputSchema = null, OutputSchema = null, ConnectionsMarked = false }, SerializedBytes);
		size = Shrink(
			definitions, size, maxBytes, static definition => definition with { InputSchema = null, OutputSchema = null, ConnectionsMarked = false }, SerializedBytes);
		size = Trim(steps, size, maxBytes, SerializedBytes);
		_ = Trim(definitions, size, maxBytes, SerializedBytes);

		return registration with { Definitions = definitions, Steps = steps };
	}

	private static string? ValidateDefinitions(IReadOnlyList<WorkflowDefinitionDescriptor> definitions)
	{
		long inputBytes = 0;
		long outputBytes = 0;
		foreach (WorkflowDefinitionDescriptor definition in definitions)
		{
			if (definition is null || !HasValidIdentity(definition))
			{
				return $"A definition needs a known kind, and a name and version of at most {MAX_NAME_LENGTH} characters, none of them a control character.";
			}

			if (ValidateEntry(definition.Name, definition.Label, definition.Description, definition.InputSchema, definition.OutputSchema) is { } problem)
			{
				return problem;
			}

			inputBytes += Utf8Bytes(definition.InputSchema);
			outputBytes += Utf8Bytes(definition.OutputSchema);
		}

		if (inputBytes > MAX_TOTAL_INPUT_SCHEMA_BYTES)
		{
			return $"The input schemas of one worker take at most {MAX_TOTAL_INPUT_SCHEMA_BYTES} bytes together.";
		}

		return outputBytes > MAX_TOTAL_OUTPUT_SCHEMA_BYTES
			? $"The output schemas of one worker's definitions take at most {MAX_TOTAL_OUTPUT_SCHEMA_BYTES} bytes together."
			: null;
	}

	private static string? ValidateSteps(IReadOnlyList<WorkflowStepDescriptor> steps)
	{
		long schemaBytes = 0;
		foreach (WorkflowStepDescriptor step in steps)
		{
			if (step is null || !HasValidIdentity(step))
			{
				return $"A step needs a name and a version of at most {MAX_NAME_LENGTH} characters, none of them a control character.";
			}

			if (ValidateEntry(step.Name, step.Label, step.Description, step.InputSchema, step.OutputSchema) is { } problem)
			{
				return problem;
			}

			schemaBytes += Utf8Bytes(step.InputSchema) + Utf8Bytes(step.OutputSchema);
		}

		return schemaBytes > MAX_TOTAL_STEP_SCHEMA_BYTES
			? $"The schemas of one worker's steps take at most {MAX_TOTAL_STEP_SCHEMA_BYTES} bytes together."
			: null;
	}

	private static string? ValidateEntry(string name, string? label, string? description, string? inputSchema, string? outputSchema)
	{
		if (label?.Length > MAX_LABEL_LENGTH || description?.Length > MAX_DESCRIPTION_LENGTH)
		{
			return $"'{name}' has a label of more than {MAX_LABEL_LENGTH} characters or a description of more than {MAX_DESCRIPTION_LENGTH}.";
		}

		return (inputSchema is null || IsValidInputSchema(inputSchema)) && (outputSchema is null || IsValidInputSchema(outputSchema))
			? null
			: $"A schema of '{name}' is not a JSON Schema document of at most {MAX_INPUT_SCHEMA_BYTES} bytes.";
	}

	private static List<WorkflowDefinitionDescriptor> FitDefinitions(IReadOnlyList<WorkflowDefinitionDescriptor> definitions)
	{
		List<WorkflowDefinitionDescriptor> fitted = [];
		long inputBytes = 0;
		long outputBytes = 0;
		foreach (WorkflowDefinitionDescriptor definition in definitions.Where(static definition => definition is not null && HasValidIdentity(definition)).Take(MAX_DEFINITIONS))
		{
			string? input = FitSchema(definition.InputSchema, ref inputBytes, MAX_TOTAL_INPUT_SCHEMA_BYTES);
			fitted.Add(definition with
			{
				InputSchema = input,
				OutputSchema = FitSchema(definition.OutputSchema, ref outputBytes, MAX_TOTAL_OUTPUT_SCHEMA_BYTES),
				Label = definition.Label?.Length > MAX_LABEL_LENGTH ? null : definition.Label,
				Description = definition.Description?.Length > MAX_DESCRIPTION_LENGTH ? null : definition.Description,
				ConnectionsMarked = definition.ConnectionsMarked && (input is not null || definition.InputSchema is null),
			});
		}

		return fitted;
	}

	private static List<WorkflowStepDescriptor> FitSteps(IReadOnlyList<WorkflowStepDescriptor> steps)
	{
		List<WorkflowStepDescriptor> fitted = [];
		long schemaBytes = 0;
		foreach (WorkflowStepDescriptor step in steps.Where(static step => step is not null && HasValidIdentity(step)).Take(MAX_STEPS))
		{
			string? input = FitSchema(step.InputSchema, ref schemaBytes, MAX_TOTAL_STEP_SCHEMA_BYTES);
			fitted.Add(step with
			{
				InputSchema = input,
				OutputSchema = FitSchema(step.OutputSchema, ref schemaBytes, MAX_TOTAL_STEP_SCHEMA_BYTES),
				Label = step.Label?.Length > MAX_LABEL_LENGTH ? null : step.Label,
				Description = step.Description?.Length > MAX_DESCRIPTION_LENGTH ? null : step.Description,
				ConnectionsMarked = step.ConnectionsMarked && (input is not null || step.InputSchema is null),
			});
		}

		return fitted;
	}

	/// <summary>Gives the schema back when it can be kept within what is left of its total, which it then counts against.</summary>
	private static string? FitSchema(string? schema, ref long total, int maxTotal)
	{
		if (!IsValidInputSchema(schema))
		{
			return null;
		}

		long bytes = Utf8Bytes(schema);
		if (total + bytes > maxTotal)
		{
			return null;
		}

		total += bytes;
		return schema;
	}

	/// <summary>Makes entries smaller, the last first, until the size is below the limit.</summary>
	private static long Shrink<T>(List<T> entries, long size, int maxBytes, Func<T, T> shrink, Func<T, long> measure)
	{
		for (int index = entries.Count - 1; index >= 0 && size >= maxBytes; index--)
		{
			T smaller = shrink(entries[index]);
			size -= measure(entries[index]) - measure(smaller);
			entries[index] = smaller;
		}

		return size;
	}

	/// <summary>Removes entries, the last first, until the size is below the limit.</summary>
	private static long Trim<T>(List<T> entries, long size, int maxBytes, Func<T, long> measure)
	{
		while (entries.Count > 0 && size >= maxBytes)
		{
			size -= measure(entries[^1]);
			entries.RemoveAt(entries.Count - 1);
		}

		return size;
	}

	private static long SerializedBytes(WorkflowDefinitionDescriptor definition) =>
		ENTRY_OVERHEAD_BYTES + EscapedBytes(definition.Name) + EscapedBytes(definition.Version) + EscapedBytes(definition.InputSchema)
		+ EscapedBytes(definition.OutputSchema) + EscapedBytes(definition.Label) + EscapedBytes(definition.Description);

	private static long SerializedBytes(WorkflowStepDescriptor step) =>
		ENTRY_OVERHEAD_BYTES + EscapedBytes(step.Name) + EscapedBytes(step.Version) + EscapedBytes(step.InputSchema)
		+ EscapedBytes(step.OutputSchema) + EscapedBytes(step.Label) + EscapedBytes(step.Description);

	/// <summary>The bytes a text takes inside its quotes, escaped as far as the default encoder escapes.</summary>
	private static long EscapedBytes(string? text)
	{
		if (text is null)
		{
			return 0;
		}

		try
		{
			return JsonEncodedText.Encode(text).EncodedUtf8Bytes.Length;
		}
		catch (ArgumentException)
		{
			// Half a surrogate pair cannot be encoded here. No character takes more than six bytes.
			return 6L * text.Length;
		}
	}

	private static long Utf8Bytes(string? text) => text is null ? 0 : Encoding.UTF8.GetByteCount(text);

	/// <summary>Determines whether a definition's kind, name and version can be kept.</summary>
	private static bool HasValidIdentity(WorkflowDefinitionDescriptor definition)
		=> Enum.IsDefined(definition.Kind)
			&& !string.IsNullOrWhiteSpace(definition.Name)
			&& definition.Name.Length <= MAX_NAME_LENGTH
			&& !definition.Name.Any(char.IsControl)
			&& (definition.Version is not { } version || (version.Length <= MAX_NAME_LENGTH && !version.Any(char.IsControl)));

	/// <summary>Determines whether a step's name and version can be kept.</summary>
	private static bool HasValidIdentity(WorkflowStepDescriptor step)
		=> !string.IsNullOrWhiteSpace(step.Name)
			&& step.Name.Length <= MAX_NAME_LENGTH
			&& !step.Name.Any(char.IsControl)
			&& step.Version is { Length: <= MAX_NAME_LENGTH } version
			&& !version.Any(char.IsControl);
}
