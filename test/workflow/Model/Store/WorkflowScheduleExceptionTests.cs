// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Covers that the store exceptions of schedules keep what a provider hands them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowScheduleExceptionTests
{
	private const string MESSAGE = "refused";
	private const string CODE = "23505";

	[Theory]
	[InlineData(typeof(WorkflowScheduleAlreadyExistsException))]
	[InlineData(typeof(WorkflowScheduleLimitExceededException))]
	[InlineData(typeof(WorkflowScheduleRevisionConflictException))]
	public void EveryConstructor_KeepsItsArguments(Type type)
	{
		InvalidOperationException inner = new("driver failed");

		WorkflowStoreException empty = Create(type);
		Assert.Null(empty.ProviderErrorCode);
		Assert.Null(empty.InnerException);

		Assert.Equal(MESSAGE, Create(type, MESSAGE).Message);

		WorkflowStoreException wrapped = Create(type, MESSAGE, inner);
		Assert.Equal(MESSAGE, wrapped.Message);
		Assert.Same(inner, wrapped.InnerException);

		WorkflowStoreException coded = Create(type, MESSAGE, CODE);
		Assert.Equal(MESSAGE, coded.Message);
		Assert.Equal(CODE, coded.ProviderErrorCode);

		WorkflowStoreException both = Create(type, MESSAGE, CODE, inner);
		Assert.Equal(MESSAGE, both.Message);
		Assert.Equal(CODE, both.ProviderErrorCode);
		Assert.Same(inner, both.InnerException);
	}

	private static WorkflowStoreException Create(Type type, params object[] arguments) =>
		Assert.IsAssignableFrom<WorkflowStoreException>(Activator.CreateInstance(type, arguments));
}
