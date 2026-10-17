// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui;

/// <summary>
/// Covers what registering a module does with its header items: a component is accepted, anything else stops the host at
/// registration, naming the module and the type.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UiModuleHeaderItemTests
{
	[Fact]
	public void AComponentType_IsAccepted()
	{
		ServiceCollection services = new();

		services.AddUiModule(Module(typeof(Probe)));

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal([new UiHeaderItem(typeof(Probe), 0)], provider.GetServices<UiModule>().Single().HeaderItems);
	}

	[Fact]
	public void ClosedGenericComponent_IsAccepted()
		=> new ServiceCollection().AddUiModule(Module(typeof(GenericProbe<int>)));

	[Fact]
	public void AModuleWithoutItems_IsAccepted()
		=> new ServiceCollection().AddUiModule(new UiModule("sample", typeof(UiModuleHeaderItemTests).Assembly));

	[Theory]
	[InlineData(typeof(PlainClass))]
	[InlineData(typeof(string))]
	[InlineData(typeof(Microsoft.AspNetCore.Components.IComponent))]
	[InlineData(typeof(AbstractProbe))]
	[InlineData(typeof(ComponentBase))]
	[InlineData(typeof(GenericProbe<>))]
	public void ATypeThatIsNotAConcreteComponent_IsRefused_NamingTheModuleAndTheType(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);
		ServiceCollection services = new();

		ArgumentException error = Assert.Throws<ArgumentException>(() => services.AddUiModule(Module(type)));

		Assert.Contains("'sample'", error.Message, StringComparison.Ordinal);
		Assert.Contains(type.Name, error.Message, StringComparison.Ordinal);
		Assert.Empty(services);
	}

	[Fact]
	public void ABadItemAmongGoodOnes_IsRefused()
	{
		UiModule module = new("sample", typeof(UiModuleHeaderItemTests).Assembly)
		{
			HeaderItems = [new UiHeaderItem(typeof(Probe), 0), new UiHeaderItem(typeof(PlainClass), 1)],
		};

		Assert.Throws<ArgumentException>(() => new ServiceCollection().AddUiModule(module));
	}

	private static UiModule Module(Type component)
		=> new("sample", typeof(UiModuleHeaderItemTests).Assembly) { HeaderItems = [new UiHeaderItem(component, 0)] };

	[SuppressMessage("Performance", "CA1812", Justification = "Named by the tests.")]
	private sealed class Probe : ComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "probe");
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Named by the tests.")]
	private sealed class GenericProbe<T> : ComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, typeof(T).Name);
	}

	private abstract class AbstractProbe : ComponentBase;

	[SuppressMessage("Performance", "CA1812", Justification = "Named by the tests.")]
	private sealed class PlainClass;
}
