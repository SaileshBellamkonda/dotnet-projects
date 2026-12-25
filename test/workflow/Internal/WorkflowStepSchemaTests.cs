// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Proves what a worker publishes about a step method. The shape of the input follows <see cref="MethodStep"/>, which
/// reads a JSON array of arguments: the schema names the arguments as object properties in the same order, and leaves out
/// the parameters the worker supplies itself.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowStepSchemaTests
{
	private readonly RecordingLogger _logger = new();

	/// <summary>A step is described under the registered name, which holds the service key of a keyed registration.</summary>
	/// <param name="name">The registered name.</param>
	[Theory]
	[InlineData("Orders/Ship")]
	[InlineData("tenant-a/Orders/Ship")]
	public void Describe_KeepsTheRegisteredNameAndVersion_AndWhatTheAttributeSays(string name)
	{
		WorkflowStepDescriptor step = WorkflowStepSchema.Describe(Method(nameof(IOrderSteps.ShipAsync)), name, "V2", JsonPayloadSerializer.Default, _logger);

		Assert.Equal((name, "V2"), (step.Name, step.Version));
		Assert.Equal(("Ship an order", "Hands the parcel to the carrier."), (step.Label, step.Description));
		Assert.Empty(_logger.Entries);
	}

	[Fact]
	public void Describe_OfAStepWithoutALabel_HasNone()
	{
		WorkflowStepDescriptor step = Describe(nameof(IOrderSteps.CountAsync));

		Assert.Equal("Step", step.Name);
		Assert.Null(step.Label);
		Assert.Null(step.Description);
	}

	[Fact]
	public void Describe_TheInput_HasOnePropertyPerArgumentInOrder_AndRequiresThoseWithoutADefault()
	{
		WorkflowStepDescriptor step = Describe(nameof(IOrderSteps.ShipAsync));

		JsonObject input = Schema(step.InputSchema);
		Assert.Equal("object", input["type"]?.ToString());
		// The context and the token stand between the arguments and take no place among them.
		Assert.Equal(["orderId", "parcels", "express", "note"], Properties(input).Select(property => property.Key));
		Assert.Equal(["orderId", "parcels"], input["required"]?.AsArray().Select(required => required!.ToString()));
		Assert.Contains("integer", At(input, "properties", "parcels", "type").ToJsonString(), StringComparison.Ordinal);
		Assert.Contains("boolean", At(input, "properties", "express", "type").ToJsonString(), StringComparison.Ordinal);
		// A parameter declared nullable takes null, and no other one does.
		Assert.Contains("\"null\"", At(input, "properties", "note", "type").ToJsonString(), StringComparison.Ordinal);
		Assert.DoesNotContain("\"null\"", At(input, "properties", "orderId", "type").ToJsonString(), StringComparison.Ordinal);
	}

	/// <summary>The result is what the step serializes: the value of a task, or the returned value itself.</summary>
	/// <param name="method">The step method.</param>
	/// <param name="type">The JSON type of its result.</param>
	[Theory]
	[InlineData(nameof(IOrderSteps.ShipAsync), "boolean")]
	[InlineData(nameof(IOrderSteps.CountAsync), "integer")]
	[InlineData(nameof(IOrderSteps.Name), "string")]
	public void Describe_TheOutput_IsTheSchemaOfTheResult(string method, string type)
	{
		ArgumentNullException.ThrowIfNull(method);

		WorkflowStepDescriptor step = Describe(method);

		Assert.Contains(type, At(Schema(step.OutputSchema), "type").ToJsonString(), StringComparison.Ordinal);
	}

	[Fact]
	public void Describe_AResultDeclaredNullable_TakesNull()
	{
		Assert.Contains("\"null\"", At(Schema(Describe(nameof(IOrderSteps.FindAsync)).OutputSchema), "type").ToJsonString(), StringComparison.Ordinal);
		Assert.DoesNotContain("\"null\"", At(Schema(Describe(nameof(IOrderSteps.Name)).OutputSchema), "type").ToJsonString(), StringComparison.Ordinal);
	}

	// The exporter of the runtime fails on a value type parameter of a constructor that defaults to "default", which
	// many result records of the step libraries have.
	[Fact]
	public void Describe_OfARecordWithAValueTypeDefaultingToDefault_KeepsItsSchemasAndMarks()
	{
		WorkflowStepDescriptor step = Describe(nameof(IOrderSteps.TimeAsync));

		Assert.NotNull(step.OutputSchema);
		JsonNode request = At(Schema(step.InputSchema), "properties", "request");
		Assert.Equal("http", At(request, "properties", "connection", "x-connection").ToString());
		Assert.Contains("string", At(request, "properties", "duration", "type").ToJsonString(), StringComparison.Ordinal);
		Assert.Equal(["connection"], request["required"]?.AsArray().Select(required => required!.ToString()));
		Assert.True(step.ConnectionsMarked);
		Assert.Empty(_logger.Entries);
	}

	/// <summary>A step without a result has no output schema.</summary>
	/// <param name="method">A step method that returns nothing.</param>
	[Theory]
	[InlineData(nameof(IOrderSteps.CancelAsync))]
	[InlineData(nameof(IOrderSteps.ArchiveAsync))]
	[InlineData(nameof(IOrderSteps.Touch))]
	public void Describe_OfAStepWithoutAResult_HasNoOutputSchema(string method)
	{
		ArgumentNullException.ThrowIfNull(method);

		WorkflowStepDescriptor step = Describe(method);

		Assert.Equal(["orderId"], Properties(Schema(step.InputSchema)).Select(property => property.Key));
		Assert.Null(step.OutputSchema);
	}

	// A schema is exported for one type at a time, so its references are only right once they are moved under the
	// parameter they belong to.
	[Fact]
	public void Describe_OfARecursiveType_KeepsEveryReferenceResolvable()
	{
		WorkflowStepDescriptor step = Describe(nameof(IOrderSteps.WalkAsync));

		JsonObject input = Schema(step.InputSchema);
		List<string> references = [.. References(input)];
		Assert.NotEmpty(references);
		Assert.All(references, reference => Assert.NotNull(Resolve(input, reference)));
		Assert.All(References(Schema(step.OutputSchema)), reference => Assert.NotNull(Resolve(Schema(step.OutputSchema), reference)));
	}

	/// <summary>
	/// A type the exporter cannot read costs the step its schemas and nothing else. The converter factory stands for code
	/// that throws something the exporter itself never would.
	/// </summary>
	/// <param name="method">The step method.</param>
	[Theory]
	[InlineData(nameof(IOrderSteps.ClashAsync))]
	[InlineData(nameof(IOrderSteps.ExplodeAsync))]
	public void Describe_OfATypeTheExporterRefuses_PublishesTheStepWithoutASchema_AndLogsOnce(string method)
	{
		ArgumentNullException.ThrowIfNull(method);

		WorkflowStepDescriptor step = Describe(method);

		Assert.Equal("Step", step.Name);
		Assert.Null(step.InputSchema);
		Assert.False(step.ConnectionsMarked);
		Assert.Single(_logger.Entries);
	}

	// The input of a generic step is its type names and then its arguments, which no object schema says.
	[Fact]
	public void Describe_OfAGenericStep_HasNoSchema()
	{
		WorkflowStepDescriptor step = Describe(nameof(IOrderSteps.EchoAsync));

		Assert.Equal("Step", step.Name);
		Assert.Null(step.InputSchema);
		Assert.Null(step.OutputSchema);
	}

	// Another serializer may spell the same type differently, so nothing is claimed about what it reads or writes.
	[Fact]
	public void Describe_WithACustomSerializer_DerivesNoSchema()
	{
		WorkflowStepDescriptor step = WorkflowStepSchema.Describe(Method(nameof(IOrderSteps.ShipAsync)), "Step", "V1", new OtherSerializer(), _logger);

		Assert.Equal(("Step", "Ship an order"), (step.Name, step.Label));
		Assert.Null(step.InputSchema);
		Assert.Null(step.OutputSchema);
		Assert.False(step.ConnectionsMarked);
	}

	private static MethodInfo Method(string name) => typeof(IOrderSteps).GetMethod(name)!;

	private WorkflowStepDescriptor Describe(string method)
		=> WorkflowStepSchema.Describe(Method(method), "Step", "V1", JsonPayloadSerializer.Default, _logger);

	private static JsonObject Schema(string? schema)
	{
		Assert.NotNull(schema);
		return Assert.IsType<JsonObject>(JsonNode.Parse(schema));
	}

	private static JsonObject Properties(JsonObject schema) => Assert.IsType<JsonObject>(schema["properties"]);

	private static JsonNode At(JsonNode schema, params string[] path)
	{
		JsonNode? node = schema;
		foreach (string segment in path)
		{
			node = node?[segment];
		}

		Assert.True(node is not null, $"The schema has nothing at {string.Join('/', path)}: {schema.ToJsonString()}");
		return node;
	}

	private static IEnumerable<string> References(JsonNode? node)
		=> node switch
		{
			JsonObject properties => properties.SelectMany(property => property.Key == "$ref" ? [property.Value!.ToString()] : References(property.Value)),
			JsonArray items => items.SelectMany(References),
			_ => [],
		};

	// A reference within the document, "#" or "#/a/b", as a JSON pointer.
	private static JsonNode? Resolve(JsonNode root, string reference)
	{
		JsonNode? node = root;
		foreach (string segment in reference.Split('/').Skip(1))
		{
			string name = segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
			node = node is JsonArray items ? items[int.Parse(name, CultureInfo.InvariantCulture)] : node?[name];
		}

		return node;
	}

	private sealed class RecordingLogger : ILogger
	{
		public List<string> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Entries.Add(formatter(state, exception));
	}

	private sealed class OtherSerializer : IPayloadSerializer
	{
		public string? Serialize(object? value) => JsonPayloadSerializer.Default.Serialize(value);

		public string? Serialize(object? value, bool formatted) => JsonPayloadSerializer.Default.Serialize(value, formatted);

		public object? Deserialize(string? data, Type targetType) => JsonPayloadSerializer.Default.Deserialize(data, targetType);
	}
}
