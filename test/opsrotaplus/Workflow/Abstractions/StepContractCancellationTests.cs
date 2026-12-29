// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Proves every asynchronous method of the OpsRotaPlus workflow-step interfaces can be cancelled: each takes a
/// <see cref="CancellationToken"/> as its last parameter, with a default so a caller that has no token can omit it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class StepContractCancellationTests
{
	private const int EXPECTED_STEP_INTERFACE_COUNT = 11;

	private static Type[] GetStepInterfaces() => typeof(IOpsRotaPlusCoreSteps).Assembly
		.GetExportedTypes()
		.Where(type => type.IsInterface)
		.ToArray();

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheAbstractionsAssembly_ExposesTheElevenStepInterfaces()
	{
		Type[] stepInterfaces = GetStepInterfaces();

		Assert.Equal(EXPECTED_STEP_INTERFACE_COUNT, stepInterfaces.Length);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheSmsStatusStep_IsItsOwnInterface_AndTheSmsSendStepHasNoStatusMember()
	{
		Assert.Null(typeof(IOpsRotaPlusSmsNotificationSteps).GetMethod("GetSmsStatusAsync"));
		Assert.NotNull(typeof(IOpsRotaPlusSmsStatusSteps).GetMethod("GetSmsStatusAsync"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryAsynchronousStepMethod_TakesACancellationTokenWithADefaultAsItsLastParameter()
	{
		List<string> violations = [];
		int asynchronousMethodCount = 0;

		foreach (Type stepInterface in GetStepInterfaces())
		{
			foreach (MethodInfo method in stepInterface.GetMethods())
			{
				if (!typeof(Task).IsAssignableFrom(method.ReturnType))
				{
					continue;
				}

				asynchronousMethodCount++;
				ParameterInfo[] parameters = method.GetParameters();
				ParameterInfo? last = parameters.Length == 0 ? null : parameters[^1];

				if (last is null || last.ParameterType != typeof(CancellationToken) || !last.HasDefaultValue)
				{
					violations.Add($"{stepInterface.Name}.{method.Name}");
				}
			}
		}

		Assert.True(asynchronousMethodCount > 0, "No asynchronous step method was found, so the check proved nothing.");
		Assert.Empty(violations);
	}
}
