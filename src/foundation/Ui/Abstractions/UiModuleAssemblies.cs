// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Lists the assemblies a router has to search for the pages of the registered modules.
/// </summary>
/// <remarks>
/// <para>
/// A Blazor router takes the application's assembly and, separately, the additional ones; passing an assembly twice, or
/// the application's again among the additional ones, is an error. Both a router component and the endpoint mapping of
/// a server take this list.
/// </para>
/// </remarks>
public static class UiModuleAssemblies
{
	/// <summary>
	/// Gets the assemblies of the modules besides the application's own.
	/// </summary>
	/// <param name="modules">The registered modules.</param>
	/// <param name="appAssembly">The assembly the router already searches.</param>
	/// <returns>Each other assembly once, in the order in which the modules first name it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="modules"/> or <paramref name="appAssembly"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<Assembly> GetAdditional(IEnumerable<UiModule> modules, Assembly appAssembly)
	{
		ArgumentNullException.ThrowIfNull(modules);
		ArgumentNullException.ThrowIfNull(appAssembly);

		return [.. modules.Select(static module => module.Assembly).Where(assembly => assembly != appAssembly).Distinct()];
	}
}
