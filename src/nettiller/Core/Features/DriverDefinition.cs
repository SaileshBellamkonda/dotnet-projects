// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// What a package supplies to add one device driver to the drivers scope: the group it belongs to, the description of its platform, and how to create the driver.
/// </summary>
/// <param name="Group">The group the driver belongs to, for example the vendor: one to 64 letters, digits, dots, hyphens or underscores. <see cref="IDriversBuilder.RemoveGroup"/> removes the drivers of a group together.</param>
/// <param name="Platform">The description of the platform. Its <see cref="PlatformDescriptor.Name"/> is the key of the driver; its aliases are further names that resolve to the same driver. The description must validate.</param>
/// <param name="Factory">Creates a new driver for every session. It receives the description of the platform as the registry holds it, so a driver that builds on the description it is given follows the changes that were made to it.</param>
/// <remarks>
/// <para>
/// The key of a driver is <see cref="PlatformDescriptor.Name"/>, so the description is the one source of truth for the name. The class behind <paramref name="Factory"/> needs no public visibility: the factory returns the
/// public <see cref="DeviceDriver"/>, so a package can keep its driver classes internal and still supply them through a verb.
/// </para>
/// <para>
/// Two definitions are equal when their group is the same text, their descriptions are the same object or equal, and their factories are the same delegate. A verb that adds a driver passes the same description and a
/// <see langword="static"/> lambda every time, so that adding the driver again is recognized as the same item and changes nothing.
/// </para>
/// </remarks>
public sealed record DriverDefinition(string Group, PlatformDescriptor Platform, Func<PlatformDescriptor, DeviceDriver> Factory);
