// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>The factory of a step that runs an interface method.</summary>
/// <param name="interfaceType">The interface whose service runs an instance method.</param>
/// <param name="method">The method the step runs.</param>
/// <param name="serviceKey">The key the service is registered under, or <see langword="null"/> when it has none.</param>
/// <remarks>
/// The worker builder reads the method back from the factory delegate, to derive the catalogue entry of the step. A
/// builder that wraps the worker builder passes the delegate on as it is, so the method is found through it too.
/// </remarks>
internal sealed class MethodStepRegistration(Type interfaceType, MethodInfo method, string? serviceKey)
{
	/// <summary>Gets the method the step runs.</summary>
	public MethodInfo Method => method;

	/// <summary>Creates the step, over the service that runs an instance method.</summary>
	/// <param name="provider">The provider of the dispatch.</param>
	/// <returns>The step.</returns>
	public MethodStep Create(IServiceProvider provider)
	{
		object? target = method.IsStatic ? null
			: serviceKey is null ? provider.GetRequiredService(interfaceType)
			: provider.GetRequiredKeyedService(interfaceType, serviceKey);

		return new MethodStep(target, method) { PayloadSerializer = provider.GetService<IPayloadSerializer>() ?? JsonPayloadSerializer.Default };
	}
}
