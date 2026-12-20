// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Reads RFC destinations from configuration and checks them, so that a mistake shows at startup and not at the first logon.
/// </summary>
internal static class RfcDestinationSettings
{
	/// <summary>The parameter names that NCo knows, found without regard to case.</summary>
	private static readonly FrozenDictionary<string, string> _knownParameters = typeof(RfcConfigParameters)
		.GetFields(BindingFlags.Public | BindingFlags.Static)
		.Where(static field => field.IsLiteral && field.FieldType == typeof(string))
		.Select(static field => (string)field.GetRawConstantValue()!)
		.Distinct(StringComparer.OrdinalIgnoreCase)
		.ToFrozenDictionary(static name => name, StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Reads one destination from each child of <paramref name="destinations"/>.
	/// </summary>
	/// <param name="destinations">The section whose children are named after the destinations and hold their parameters.</param>
	/// <returns>The parameters of each destination, under the names that NCo uses.</returns>
	/// <exception cref="InvalidOperationException">Thrown when there is no destination or a destination is not usable; the message lists every problem and no value.</exception>
	public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Read(IConfiguration destinations)
	{
		Dictionary<string, IReadOnlyDictionary<string, string>> result = new(StringComparer.Ordinal);
		List<string> problems = [];

		foreach (IConfigurationSection destination in destinations.GetChildren())
		{
			Dictionary<string, string> parameters = new(StringComparer.Ordinal);
			foreach (IConfigurationSection setting in destination.GetChildren())
			{
				if (!_knownParameters.TryGetValue(setting.Key, out string? name))
				{
					problems.Add($"'{destination.Key}': '{setting.Key}' is not an NCo parameter.");
				}
				else if (!string.IsNullOrWhiteSpace(setting.Value))
				{
					parameters[name] = setting.Value;
				}
			}

			CheckTarget(destination.Key, parameters, problems);
			result[destination.Key] = parameters;
		}

		if (result.Count == 0)
		{
			problems.Add("The section has no destination.");
		}

		return problems.Count == 0
			? result
			: throw new InvalidOperationException($"The SAP destination configuration is not usable. {string.Join(" ", problems)}");
	}

	/// <summary>Checks that a destination says where to connect, in one way only.</summary>
	/// <param name="destination">The destination name.</param>
	/// <param name="parameters">Its parameters.</param>
	/// <param name="problems">The list to add to.</param>
	private static void CheckTarget(string destination, Dictionary<string, string> parameters, List<string> problems)
	{
		bool direct = parameters.ContainsKey(RfcConfigParameters.AppServerHost);
		bool balanced = parameters.ContainsKey(RfcConfigParameters.MessageServerHost);
		bool webSocket = parameters.ContainsKey(RfcConfigParameters.WebsocketHost);

		if ((direct ? 1 : 0) + (balanced ? 1 : 0) + (webSocket ? 1 : 0) != 1)
		{
			problems.Add($"'{destination}': set exactly one of ASHOST, MSHOST and WSHOST.");
		}

		if (direct && !parameters.ContainsKey(RfcConfigParameters.SystemNumber) && !parameters.ContainsKey(RfcConfigParameters.AppServerService))
		{
			problems.Add($"'{destination}': ASHOST needs SYSNR or ASSERV.");
		}

		if (balanced && !parameters.ContainsKey(RfcConfigParameters.SystemID) && !parameters.ContainsKey(RfcConfigParameters.MessageServerService))
		{
			problems.Add($"'{destination}': MSHOST needs SYSID or MSSERV.");
		}

		if (webSocket && !parameters.ContainsKey(RfcConfigParameters.WebsocketPort))
		{
			problems.Add($"'{destination}': WSHOST needs WSPORT.");
		}
	}
}
