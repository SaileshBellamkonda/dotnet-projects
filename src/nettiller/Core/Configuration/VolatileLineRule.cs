// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// A line that a device rewrites on every read of an unchanged configuration, which a plugin asks the configuration hash to leave out.
/// </summary>
/// <param name="Pattern">
/// The .NET regular expression that is matched against one line (without its terminator and trailing white space); a line that matches is not part of the hash. It has at most 1024 characters and must be a
/// pattern the linear-time regular expression engine can run, so a lookaround or a back reference is refused when the rule is added.
/// </param>
/// <param name="DeviceType">
/// The device type key the rule is limited to (for example <c>acme_os</c>), or <see langword="null"/> for a rule that applies to every device type. The device type names a platform and no protocol, so the rule
/// applies to every session protocol, and the comparison does not depend on case. A value that is empty or white space is refused.
/// </param>
/// <param name="Evidence">One sentence saying what the device prints and why the line differs between two reads; free text for the people who maintain the rule, never read by the code.</param>
/// <remarks>
/// <para>
/// Add the rule with <see cref="ConfigBuilderExtensions.AddVolatileLineRule"/>. The rules are values: a rule with the same pattern and device type as one that was added is the same rule, whatever its evidence.
/// </para>
/// </remarks>
public sealed record VolatileLineRule(string Pattern, string? DeviceType = null, string? Evidence = null);
