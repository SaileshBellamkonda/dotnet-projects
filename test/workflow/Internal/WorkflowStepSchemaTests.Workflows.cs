// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>A workflow input is marked, and its statement checked, as the input of a step is.</summary>
public sealed partial class WorkflowStepSchemaTests
{
	[Fact]
	public void TryDerive_OfAWorkflowInput_MarksSecretsToo()
	{
		string? schema = WorkflowInputSchema.TryDerive(typeof(Login), _logger);

		Assert.Equal("true", At(Schema(schema), "properties", "password", "writeOnly").ToString());
	}

	/// <summary>A workflow input is published as marked only when the workflow states it.</summary>
	/// <param name="declared">Whether the workflow states that its connections are marked.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void DescribeWorkflowInput_PublishesTheStatementOnlyWhenItIsMade(bool declared)
	{
		(string? schema, bool marked) = WorkflowInputSchema.Describe(typeof(Positional), declared, _logger);

		Assert.Equal("http", At(Schema(schema), "properties", "connection", "x-connection").ToString());
		Assert.Equal(declared, marked);
		Assert.Empty(_logger.Entries);
	}

	[Fact]
	public void DescribeWorkflowInput_WithAHiddenMark_DoesNotPublishTheStatement_AndSaysSo()
	{
		(string? schema, bool marked) = WorkflowInputSchema.Describe(typeof(Hidden), connectionsDeclared: true, _logger);

		Assert.NotNull(schema);
		Assert.False(marked);
		Assert.Single(_logger.Entries);
	}

	[Fact]
	public void DescribeWorkflowInput_OfATypeTheExporterRefuses_HasNoSchemaAndNoStatement()
	{
		(string? schema, bool marked) = WorkflowInputSchema.Describe(typeof(Explosive), connectionsDeclared: true, _logger);

		Assert.Null(schema);
		Assert.False(marked);
		Assert.Single(_logger.Entries);
	}
}
