// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Covers the contract of the hook that lets a module rewrite the address of its navigation entries: what it names, what it
/// gives for an address and that it is only an interface.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UiNavLinkResolverTests
{
	[Fact]
	public void TheResolver_NamesItsModule_GivesAnAddress_AndRaisesChanged()
	{
		Resolver resolver = new();
		int raised = 0;
		resolver.Changed += (_, _) => raised++;

		resolver.Raise();

		Assert.Equal("reports", ((IUiNavLinkResolver)resolver).ModuleId);
		Assert.Equal("a/b?x=1", ((IUiNavLinkResolver)resolver).Resolve("a/b?x=1"));
		Assert.Equal(1, raised);
	}

	[Fact]
	public void TheContract_IsAnInterfaceOfTheUiNamespace_WithTheModuleIdTheAddressAndTheEvent()
	{
		Type contract = typeof(IUiNavLinkResolver);

		Assert.True(contract.IsInterface);
		Assert.Equal("GoldBull.Ui", contract.Namespace);
		Assert.Equal(
			["Changed", "ModuleId", "Resolve"],
			contract.GetMembers().Where(static member => member.MemberType is System.Reflection.MemberTypes.Event or System.Reflection.MemberTypes.Method or System.Reflection.MemberTypes.Property)
				.Select(static member => member.Name)
				.Where(static name => !name.StartsWith("add_", StringComparison.Ordinal) && !name.StartsWith("remove_", StringComparison.Ordinal) && !name.StartsWith("get_", StringComparison.Ordinal))
				.Order(StringComparer.Ordinal));
	}

	private sealed class Resolver : IUiNavLinkResolver
	{
		public string ModuleId => "reports";

		public event EventHandler? Changed;

		public string Resolve(string href) => href;

		public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
	}
}
