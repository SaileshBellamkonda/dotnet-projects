// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>Reads a delivery in the format of its source.</summary>
public static class AlertParser
{
	/// <summary>Reads one delivery.</summary>
	/// <param name="body">The body of the delivery.</param>
	/// <param name="hook">The hook the delivery arrived on.</param>
	/// <param name="source">The settings of the hook.</param>
	/// <returns>The signal, with its texts cleaned and capped.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="hook"/> is <see langword="null"/> or white space.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
	/// <exception cref="AlertParseException">Thrown when the delivery cannot be read.</exception>
	public static AlertSignalV1 Parse(JsonNode? body, string hook, AlertSourceOptions source)
	{
		ArgumentNullException.ThrowIfNull(source);

		return source.Format switch
		{
			AlertFormat.Alertmanager => AlertmanagerParser.Parse(body, hook),
			AlertFormat.Grafana => GrafanaParser.Parse(body, hook),
			AlertFormat.Generic => GenericAlertParser.Parse(body, hook, source.Generic),
			_ => throw new AlertParseException("The setting Format is not a known format.")
		};
	}
}
