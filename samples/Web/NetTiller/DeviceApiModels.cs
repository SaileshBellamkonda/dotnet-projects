// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>The body of <c>POST /devices/{host}/show</c>.</summary>
/// <param name="Command">The command to run; must pass <see cref="CommandPolicy"/>.</param>
/// <param name="Parse">Whether to also parse the output into records with the bundled ntc-templates.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the JSON request body binder.")]
internal sealed record ShowRequest(string? Command, bool Parse = false);

/// <summary>The answer of a show command. The output is redacted; parsed records come straight from the parser.</summary>
/// <param name="Device">The inventory name.</param>
/// <param name="Command">The command that ran.</param>
/// <param name="Output">The redacted command output.</param>
/// <param name="Parsed">The parsed records when parsing was requested and succeeded.</param>
/// <param name="ParseError">Why parsing produced nothing, when it was requested.</param>
/// <param name="DurationMs">How long the whole operation (connect, run, disconnect) took.</param>
internal sealed record ShowResponse(string Device, string Command, string Output, IReadOnlyList<ParsedRecord>? Parsed, string? ParseError, double DurationMs);

/// <summary>The answer of <c>GET /lab/{host}/version</c>.</summary>
/// <param name="Domain">The credential domain that served the request.</param>
/// <param name="Device">The inventory name.</param>
/// <param name="Command">The version command that ran.</param>
/// <param name="Output">The redacted output.</param>
/// <param name="Parsed">The parsed records, for platforms with a template.</param>
internal sealed record VersionResponse(string Domain, string Device, string Command, string Output, IReadOnlyList<ParsedRecord>? Parsed);

/// <summary>The answer of <c>GET /drivers</c>.</summary>
/// <param name="Count">The number of registered device types.</param>
/// <param name="DeviceTypes">The registered device types, sorted.</param>
internal sealed record DriversResponse(int Count, IReadOnlyList<string> DeviceTypes);

/// <summary>One line of <c>GET /devices</c>. It never carries credentials.</summary>
/// <param name="Name">The inventory name.</param>
/// <param name="Host">The address.</param>
/// <param name="Port">The port, when set.</param>
/// <param name="DeviceType">The device type, when set.</param>
/// <param name="Domain">The credential domain.</param>
internal sealed record DeviceSummary(string Name, string Host, int? Port, string? DeviceType, string Domain);
