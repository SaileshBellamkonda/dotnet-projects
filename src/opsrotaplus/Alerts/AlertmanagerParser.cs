// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Alerts.Internal;

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>Reads the webhook payload of Alertmanager, version 4.</summary>
public static class AlertmanagerParser
{
	/// <summary>Reads one delivery.</summary>
	/// <param name="body">The body of the delivery.</param>
	/// <param name="source">The name of the source, usually the hook.</param>
	/// <returns>The signal, with its texts cleaned and capped.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="source"/> is <see langword="null"/> or white space.</exception>
	/// <exception cref="AlertParseException">Thrown when the body is not a version 4 payload.</exception>
	public static AlertSignalV1 Parse(JsonNode? body, string source)
		=> EnvelopeParser.Parse(body, source, "4");
}
