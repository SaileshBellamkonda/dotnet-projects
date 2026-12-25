// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// The marks of the schemas: <see cref="Attributes.SecretValueAttribute"/> says <c>writeOnly</c> and
/// <see cref="Attributes.ConnectionNameAttribute"/> says <c>x-connection</c> with the connection type, wherever the
/// member stands. The statement that everything is marked is published only when that holds.
/// </summary>
public sealed partial class WorkflowStepSchemaTests
{
	/// <summary>Each member carries its mark at the place a consumer finds it.</summary>
	/// <param name="path">Where the mark stands in the input schema, the segments separated by <c>/</c>.</param>
	/// <param name="expected">The value of the mark.</param>
	[Theory]
	[InlineData("properties/token/writeOnly", "true")]
	[InlineData("properties/keys/writeOnly", "true")]
	[InlineData("properties/connection/x-connection", "*")]
	[InlineData("properties/http/x-connection", "http")]
	[InlineData("properties/login/properties/password/writeOnly", "true")]
	[InlineData("properties/targets/items/properties/connection/x-connection", "smtp")]
	[InlineData("properties/logins/additionalProperties/properties/password/writeOnly", "true")]
	[InlineData("properties/bundle/properties/tokens/writeOnly", "true")]
	[InlineData("properties/bundle/properties/connections/x-connection", "sql")]
	// The attribute of a positional record parameter stands on the constructor parameter, not on the property.
	[InlineData("properties/positional/properties/connection/x-connection", "http")]
	[InlineData("properties/positional/properties/key/writeOnly", "true")]
	[InlineData("properties/node/properties/key/writeOnly", "true")]
	[InlineData("properties/node/properties/next/properties/key/writeOnly", "true")]
	public void Describe_MarksSecretsAndConnectionsAtEveryDepth(string path, string expected)
	{
		ArgumentNullException.ThrowIfNull(path);

		WorkflowStepDescriptor step = Describe(nameof(IOrderSteps.ConnectAsync));

		Assert.Equal(expected, At(Schema(step.InputSchema), path.Split('/')).ToString());
	}

	[Fact]
	public void Describe_LeavesAnUnmarkedMemberAlone_AndMarksTheResultToo()
	{
		WorkflowStepDescriptor step = Describe(nameof(IOrderSteps.ConnectAsync));

		Assert.Equal("true", At(Schema(step.OutputSchema), "properties", "password", "writeOnly").ToString());
		System.Text.Json.Nodes.JsonNode user = At(Schema(step.InputSchema), "properties", "login", "properties", "user");
		Assert.Null(user["writeOnly"]);
		Assert.Null(user["x-connection"]);
	}

	/// <summary>The statement is published only when the schema can show every mark.</summary>
	/// <param name="method">A step that states that its connections are marked.</param>
	/// <param name="published">Whether the statement is published.</param>
	/// <param name="logged">How many things are reported.</param>
	[Theory]
	[InlineData(nameof(IOrderSteps.ConnectAsync), true, 0)]
	// A converter writes the type its own way, so the schema shows nothing of it: a mark it hides is a mark missing.
	[InlineData(nameof(IOrderSteps.HideAsync), false, 1)]
	[InlineData(nameof(IOrderSteps.HideDeepAsync), false, 1)]
	// With nothing marked inside, a converter hides nothing the author has stated.
	[InlineData(nameof(IOrderSteps.SealAsync), true, 0)]
	[InlineData(nameof(IOrderSteps.HideOneAsync), false, 1)]
	[InlineData(nameof(IOrderSteps.GuardAsync), true, 0)]
	[InlineData(nameof(IOrderSteps.ChooseAsync), true, 0)]
	public void Describe_PublishesConnectionsMarked_OnlyWhenEveryMarkShows(string method, bool published, int logged)
	{
		ArgumentNullException.ThrowIfNull(method);

		WorkflowStepDescriptor step = Describe(method);

		Assert.NotNull(step.InputSchema);
		Assert.Equal(published, step.ConnectionsMarked);
		Assert.Equal(logged, _logger.Entries.Count);
	}

	/// <summary>A mark is found wherever the value it stands on is described.</summary>
	/// <param name="method">A step method.</param>
	/// <param name="path">Where the mark stands in the input schema.</param>
	[Theory]
	[InlineData(nameof(IOrderSteps.GuardAsync), "properties/value/properties/value/writeOnly")]
	[InlineData(nameof(IOrderSteps.StampAsync), "properties/value/properties/key/writeOnly")]
	[InlineData(nameof(IOrderSteps.KeyAsync), "properties/value/properties/key/writeOnly")]
	// A derived type is one of the alternatives of its base.
	[InlineData(nameof(IOrderSteps.ChooseAsync), "properties/value/anyOf/0/properties/key/writeOnly")]
	public void Describe_MarksAMemberBehindAConverterAndInADerivedType(string method, string path)
	{
		ArgumentNullException.ThrowIfNull(method);
		ArgumentNullException.ThrowIfNull(path);

		WorkflowStepDescriptor step = Describe(method);

		System.Text.Json.Nodes.JsonNode? node = Schema(step.InputSchema);
		foreach (string segment in path.Split('/'))
		{
			node = node is System.Text.Json.Nodes.JsonArray items ? items[int.Parse(segment, CultureInfo.InvariantCulture)] : node?[segment];
		}

		Assert.Equal("true", node?.ToString());
	}

	[Fact]
	public void Describe_OfAStepThatStatesNothing_MarksItsSchema_WithoutClaimingIt()
	{
		WorkflowStepDescriptor step = Describe(nameof(IOrderSteps.LoginAsync));

		Assert.Equal("true", At(Schema(step.InputSchema), "properties", "login", "properties", "password", "writeOnly").ToString());
		Assert.False(step.ConnectionsMarked);
	}
}
