// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Rest;

// The exceptions a caller may construct or catch: the usual constructors, without the details a step or the loader fills in.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestExceptionTests
{
	[Fact]
	public void StandardConstructors_KeepMessageAndCauseAndHaveNoDetails()
	{
		InvalidOperationException cause = new("cause");

		foreach (RestOperationException failure in (RestOperationException[])[new(), new("text"), new("text", cause)])
		{
			Assert.NotEmpty(failure.Message);
			Assert.Equal((null, null, null), (failure.Connector, failure.Operation, failure.Status));
		}

		foreach (RestOperationTransientException failure in (RestOperationTransientException[])[new(), new("text"), new("text", cause)])
		{
			Assert.NotEmpty(failure.Message);
			Assert.Equal((null, null, null), (failure.Connector, failure.Operation, failure.Status));
		}

		foreach (RestConnectorDefinitionException failure in (RestConnectorDefinitionException[])[new(), new("text"), new("text", cause)])
		{
			Assert.NotEmpty(failure.Message);
			Assert.Equal((null, null), (failure.Operation, failure.Member));
		}

		Assert.Same(cause, new RestOperationException("text", cause).InnerException);
		Assert.Same(cause, new RestOperationTransientException("text", cause).InnerException);
		Assert.Same(cause, new RestConnectorDefinitionException("text", cause).InnerException);
	}
}
