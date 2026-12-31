// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Rest.Published;

/// <summary>Runs one published operation of its worker's hub, so that a connector can be tried with a connection.</summary>
/// <remarks>Its input is an object of <c>connector</c>, <c>version</c>, <c>operation</c>, <c>connection</c> and <c>arguments</c>. It schedules the step by name, so the rules of published steps apply as to any call, and it does not retry.</remarks>
internal sealed class RestPublishedTestWorkflow(string prefix) : WorkflowDefinition
{
	public override async Task<string?> Execute(WorkflowRunContext context, string? input)
	{
		ArgumentNullException.ThrowIfNull(context);
		(RestPublishedName name, string connection, JsonElement? arguments) = Read(input);
		JsonElement answer = await context.ScheduleStep<JsonElement>(
			$"{prefix}{name.Connector}/{name.Operation}",
			string.Create(CultureInfo.InvariantCulture, $"V{name.Version}"),
			connection,
			arguments).ConfigureAwait(true);
		return answer.GetRawText();
	}

	private static (RestPublishedName Name, string Connection, JsonElement? Arguments) Read(string? input)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(input ?? string.Empty);
			JsonElement root = document.RootElement;
			string? connector = root.GetProperty("connector").GetString();
			string? operation = root.GetProperty("operation").GetString();
			string? connection = root.GetProperty("connection").GetString();
			int version = root.GetProperty("version").GetInt32();
			if (connection is not null && RestPublishedName.IsValid(connector, operation, version))
			{
				JsonElement? arguments = root.TryGetProperty("arguments", out JsonElement value) ? value.Clone() : null;
				// IsValid accepts no null name.
				return (new RestPublishedName(connector!, operation!, version), connection, arguments);
			}
		}
		catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
		{
			// The message of the parser can quote the input.
		}

		throw new InvalidOperationException("The input of a connector test names a connector, a version, an operation and a connection.");
	}
}
