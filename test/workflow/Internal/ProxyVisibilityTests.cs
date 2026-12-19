// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Proves the three <see cref="DispatchProxy"/> classes behind <c>CreateClient</c> are not part of the public surface of the
/// assembly, and that they still produce working proxies from there.
/// </summary>
/// <remarks>
/// The proxy type is generated in a dynamic assembly that ignores the access checks of the assembly of a non-public base type, so
/// <see cref="DispatchProxy"/> does not need a public base class. The behavior tests of each proxy are the proof that the proxy still
/// works once the class is internal.
/// </remarks>
public sealed class ProxyVisibilityTests
{
	[Theory]
	[InlineData(typeof(StepClientProxy))]
	[InlineData(typeof(RetryStepClientProxy))]
	[InlineData(typeof(StepDeadlineProxy))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheProxyClass_IsNotExportedByTheAssembly(Type proxy)
	{
		ArgumentNullException.ThrowIfNull(proxy);

		Assert.False(proxy.IsVisible);
		Assert.DoesNotContain(proxy, typeof(WorkflowRunContext).Assembly.GetExportedTypes());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheAssembly_ExportsNoTypeOfTheInternalNamespaceThatDerivesFromDispatchProxy()
	{
		Type[] exported = [.. typeof(WorkflowRunContext).Assembly.GetExportedTypes().Where(static type => typeof(DispatchProxy).IsAssignableFrom(type))];

		Assert.Empty(exported);
	}
}
