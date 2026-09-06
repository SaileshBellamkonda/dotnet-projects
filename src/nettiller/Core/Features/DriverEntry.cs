// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// One driver in the driver model: its definition, the owner that added it, and what the model needs to register its keys and to apply what was removed from under it.
/// </summary>
/// <remarks>
/// <para>
/// The keys of a driver are its names: the name of its platform and each alias, one registry key each. A key names a platform and no protocol; a protocol is accepted by the way it logs in, which the description of the platform lists
/// (<see cref="PlatformDescriptor.AcceptedLogins"/>). Registering the keys does not create a driver, so a driver whose factory throws is found when it is used, not when it is added.
/// </para>
/// <para>
/// A driver that was created for a session carries the description of its platform. When the model removed a driver that this one names in its template fallbacks, the entry remembers the names it removed, and the
/// driver that the registry creates is given a description without them. The Enter sequence that the host chose for the driver (<see cref="DriversBuilderExtensions.UpdateEnterSequence"/>) is kept the same way and is put in the description of
/// the driver the registry creates.
/// </para>
/// </remarks>
/// <param name="owner">The package that added the driver, a constant.</param>
/// <param name="definition">The definition of the driver.</param>
/// <param name="isProtected">Whether the driver is protected from removal.</param>
internal sealed class DriverEntry(string owner, DriverDefinition definition, bool isProtected)
{
	/// <summary>Gets the package that added the driver.</summary>
	/// <value>The owner the driver was added with; it does not change when the driver is updated.</value>
	internal string Owner { get; } = owner;

	/// <summary>Gets or sets the definition of the driver.</summary>
	/// <value>The definition the driver was added with, or the one an update replaced it with.</value>
	internal DriverDefinition Definition { get; set; } = definition;

	/// <summary>Gets whether the driver is protected from removal.</summary>
	/// <value><see langword="true"/> for the generic driver, which serves the terminal servers too.</value>
	internal bool IsProtected { get; } = isProtected;

	/// <summary>Gets the names of the template fallbacks that were removed because the platform they named was removed.</summary>
	/// <value>A set that compares ignoring case; empty until a driver that this one names is removed.</value>
	internal HashSet<string> PrunedFallbacks { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets the Enter sequence that the host chose for the driver.</summary>
	/// <value>The characters of the sequence, or <see langword="null"/> (the default) for the one of the description of the platform.</value>
	internal string? EnterSequence { get; set; }

	/// <summary>Gets the key of the driver.</summary>
	/// <value>The name of the platform of the definition.</value>
	internal string Name => Definition.Platform.Name;

	/// <summary>Gets the name of the driver and its aliases.</summary>
	/// <returns>The name first, then the aliases of the description.</returns>
	internal IEnumerable<string> Names() => [Name, .. Definition.Platform.Aliases];

	/// <summary>Determines whether a name is the name of the driver or one of its aliases.</summary>
	/// <param name="name">The name, compared ignoring case.</param>
	/// <returns><see langword="true"/> when the driver answers to <paramref name="name"/>.</returns>
	internal bool HasName(string name) => Names().Contains(name, StringComparer.OrdinalIgnoreCase);

	/// <summary>Registers the keys of the driver in a registry builder.</summary>
	/// <param name="builder">The registry builder.</param>
	internal void AddTo(DeviceDriverRegistryBuilder builder)
	{
		Func<PlatformDescriptor, DeviceDriver> create = Definition.Factory;
		PlatformDescriptor platform = Definition.Platform;
		string[] pruned = [.. PrunedFallbacks];
		string? enterSequence = EnterSequence;
		Func<DeviceDriver> factory = () => Adopt(create(platform), pruned, enterSequence);
		foreach (string name in Names())
		{
			_ = builder.Add(name, factory);
		}
	}

	private static DeviceDriver Adopt(DeviceDriver driver, string[] pruned, string? enterSequence)
	{
		if (enterSequence is not null)
		{
			driver.ReplaceDescriptor(driver.Platform with { Terminal = driver.Platform.Terminal with { EnterSequence = enterSequence } });
		}

		if (pruned.Length > 0 && driver.Platform.TemplateFallbackPlatforms.Any(fallback => pruned.Contains(fallback, StringComparer.OrdinalIgnoreCase)))
		{
			driver.ReplaceDescriptor(driver.Platform with { TemplateFallbackPlatforms = [.. driver.Platform.TemplateFallbackPlatforms.Where(fallback => !pruned.Contains(fallback, StringComparer.OrdinalIgnoreCase))] });
		}

		return driver;
	}
}
