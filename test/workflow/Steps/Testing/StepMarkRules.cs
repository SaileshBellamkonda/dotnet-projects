// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Store;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Testing;

/// <summary>Finds the steps and workflows of a library that are not marked as a definition needs them to be.</summary>
/// <remarks>Only what the worker publishes is looked at, so a step registered as a plain definition is not seen.</remarks>
public static class StepMarkRules
{
	// A string member whose name holds one of these holds a secret, unless the library says otherwise.
	private static readonly string[] SECRET_NAMES = ["password", "secret", "token", "passphrase", "privatekey", "apikey"];

	// How deep arrays, dictionaries, unions and references are followed to find what a member holds.
	private const int MAX_WRAPPER_DEPTH = 8;

	/// <summary>Registers a library on a worker over a store in memory and checks what the worker publishes.</summary>
	/// <param name="register">Registers the steps and workflows of the library.</param>
	/// <param name="expectations">What the library says about its own marks, or <see langword="null"/> for nothing.</param>
	/// <param name="cancellationToken">A token that cancels the wait for the worker.</param>
	/// <returns>A task that returns one sentence for each violation, empty for a library that marks everything.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="register"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<string>> FindAsync(
		Action<IWorkflowWorkerBuilder> register,
		StepMarkExpectations? expectations = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(register);

		expectations ??= new StepMarkExpectations();
		WorkflowWorkerInfo published = await PublishAsync(register, cancellationToken).ConfigureAwait(false);
		SortedSet<string> violations = new(StringComparer.Ordinal);
		HashSet<string> marked = new(StringComparer.Ordinal);

		IEnumerable<(string Key, bool ConnectionsMarked, string? InputSchema)> entries = published.Steps
			.Select(static step => ($"{step.Name}@{step.Version}", step.ConnectionsMarked, step.InputSchema))
			.Concat(published.Definitions
				.Where(static definition => definition.Kind == WorkflowDefinitionKind.Workflow)
				.Select(static definition => ($"{definition.Name}@{definition.Version}", definition.ConnectionsMarked, definition.InputSchema)));

		foreach ((string key, bool connectionsMarked, string? inputSchema) in entries)
		{
			bool listed = expectations.Unmarked.Contains(key, StringComparer.Ordinal);
			if (listed)
			{
				if (connectionsMarked)
				{
					violations.Add($"{key} is listed as unmarked but declares ConnectionsMarked.");
				}

				continue;
			}

			if (!connectionsMarked)
			{
				violations.Add($"{key} does not declare ConnectionsMarked.");
			}
			else if (inputSchema is not null && JsonNode.Parse(inputSchema) is JsonObject root)
			{
				new Walker(root, key, expectations, violations, marked).Walk(root, string.Empty, []);
			}
		}

		foreach (string expected in expectations.Connections.Where(expected => !marked.Contains(expected)))
		{
			violations.Add($"{expected} is expected to be marked with [ConnectionName] but is not.");
		}

		return [.. violations];
	}

	/// <summary>Runs a worker long enough to read what it tells the registry.</summary>
	private static async Task<WorkflowWorkerInfo> PublishAsync(Action<IWorkflowWorkerBuilder> register, CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		_ = services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		_ = services.AddWorkflowWorker(register);
		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(false))
		{
			WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
			IWorkflowWorkerRegistry registry = (IWorkflowWorkerRegistry)provider.GetRequiredService<IWorkflowStore>();
			await worker.StartAsync(cancellationToken).ConfigureAwait(false);
			IReadOnlyList<WorkflowWorkerInfo>? workers;
			while ((workers = await registry.ListWorkersAsync(cancellationToken).ConfigureAwait(false)) is not { Count: > 0 })
			{
				await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken).ConfigureAwait(false);
			}

			await worker.StopAsync(forced: true, cancellationToken).ConfigureAwait(false);
			return workers[0];
		}
	}

	/// <summary>Reads the members of one input schema.</summary>
	private sealed class Walker(JsonObject root, string key, StepMarkExpectations expectations, SortedSet<string> violations, HashSet<string> marked)
	{
		public void Walk(JsonNode? node, string path, HashSet<string> followed)
		{
			if (node is not JsonObject schema)
			{
				return;
			}

			if (schema["$ref"]?.GetValue<string>() is { } reference)
			{
				// A type that holds itself points back at a schema that is being read.
				if (followed.Add(reference))
				{
					Walk(Resolve(reference), path, followed);
					followed.Remove(reference);
				}

				return;
			}

			foreach (JsonNode? option in Options(schema))
			{
				Walk(option, path, followed);
			}

			if (schema["properties"] is JsonObject properties)
			{
				foreach ((string name, JsonNode? member) in properties)
				{
					string memberPath = path.Length == 0 ? name : $"{path}.{name}";
					Check(member, memberPath, name);
					Walk(member, memberPath, followed);
				}
			}

			Walk(schema["items"], path + "[]", followed);
			Walk(schema["additionalProperties"], path + "{}", followed);
		}

		private void Check(JsonNode? member, string path, string name)
		{
			List<JsonObject> parts = [];
			Unwrap(member, 0, parts);
			bool connection = parts.Exists(static part => part.ContainsKey("x-connection"));
			if (connection)
			{
				marked.Add($"{key}:{path}");
				marked.Add($"{key}:{path}[]");
				marked.Add($"{key}:{path}{{}}");
			}

			if (!parts.Exists(IsText))
			{
				return;
			}

			if (!connection && name.Contains("connection", StringComparison.OrdinalIgnoreCase))
			{
				violations.Add($"{key}:{path} is a connection name but is not marked with [ConnectionName].");
			}

			if (SECRET_NAMES.Any(secret => name.Contains(secret, StringComparison.OrdinalIgnoreCase))
				&& !parts.Exists(static part => part["writeOnly"]?.GetValue<bool>() == true)
				&& !expectations.NotSecret.Contains($"{key}:{path}", StringComparer.Ordinal))
			{
				violations.Add($"{key}:{path} is a secret but is not marked with [SecretValue].");
			}
		}

		// The schema of a member and of what it wraps: array items, dictionary values, union options and references.
		private void Unwrap(JsonNode? node, int depth, List<JsonObject> parts)
		{
			if (node is not JsonObject schema || depth > MAX_WRAPPER_DEPTH)
			{
				return;
			}

			parts.Add(schema);
			if (schema["$ref"]?.GetValue<string>() is { } reference)
			{
				Unwrap(Resolve(reference), depth + 1, parts);
			}

			foreach (JsonNode? option in Options(schema))
			{
				Unwrap(option, depth + 1, parts);
			}

			Unwrap(schema["items"], depth + 1, parts);
			Unwrap(schema["additionalProperties"], depth + 1, parts);
		}

		private static IEnumerable<JsonNode?> Options(JsonObject schema)
			=> ((string[])["anyOf", "oneOf", "allOf"]).SelectMany(keyword => schema[keyword] as JsonArray ?? []);

		private static bool IsText(JsonObject schema)
			=> schema["type"] switch
			{
				JsonValue type => type.GetValue<string>() == "string",
				JsonArray types => types.Any(static type => type?.GetValue<string>() == "string"),
				_ => false,
			};

		// A reference is a JSON pointer from the root of the schema.
		private JsonNode? Resolve(string reference)
		{
			JsonNode? node = root;
			foreach (string step in reference.Split('/').Skip(1))
			{
				string name = step.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
				node = node is JsonArray items ? items[int.Parse(name, CultureInfo.InvariantCulture)] : node?[name];
			}

			return node;
		}
	}
}
