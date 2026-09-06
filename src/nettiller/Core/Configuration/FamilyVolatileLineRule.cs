// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// A line that a device rewrites on every read of an unchanged configuration, which a package asks the configuration hash to leave out for every device type of one config family.
/// </summary>
/// <param name="Family">
/// The config family the rule is limited to (<see cref="ConfigFamilyId.FromName"/>): the family that the description of a platform names (<see cref="PlatformDescriptor.ConfigFamily"/>) or that a device type is switched to
/// (<see cref="ConfigBuilderExtensions.AddConfigFamilyName"/>, <see cref="ConfigBuilderExtensions.AddConfigFamilyPrefix"/>). The default value, <see cref="ConfigFamilyId.All"/>, is refused: a rule for every device type is a
/// <see cref="VolatileLineRule"/> without a device type.
/// </param>
/// <param name="Pattern">
/// The .NET regular expression that is matched against one line (without its terminator and trailing white space); a line that matches is not part of the hash. It has at most 1024 characters and must be a
/// pattern the linear-time regular expression engine can run, so a lookaround or a back reference is refused when the rule is added.
/// </param>
/// <param name="Evidence">One sentence saying what the device prints and why the line differs between two reads; free text for the people who maintain the rule, never read by the code.</param>
/// <remarks>
/// <para>
/// Add the rule with <see cref="ConfigBuilderExtensions.AddFamilyVolatileLineRule"/>. The rule applies to the device types that resolve to <paramref name="Family"/>, and to the device types that resolve to <see cref="ConfigFamilyId.All"/> (a
/// device type nothing names, which has always applied the patterns of every family). The rules are values: a rule with the same family and pattern as one that was added is the same rule, whatever its evidence.
/// </para>
/// </remarks>
public sealed record FamilyVolatileLineRule(ConfigFamilyId Family, string Pattern, string? Evidence = null);
