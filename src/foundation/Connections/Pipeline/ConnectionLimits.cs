// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Pipeline;

/// <summary>Reads the response size limit of a connection, at host start and when a client is built.</summary>
internal static class ConnectionLimits
{
	public const string MAX_RESPONSE_BYTES = "MaxResponseBytes";

	private const int DEFAULT_RESPONSE_BYTES = 1024 * 1024;

	/// <summary>Gets the most bytes of a response body.</summary>
	/// <param name="connectionName">The name of the connection.</param>
	/// <param name="setting">The value of the setting, or <see langword="null"/> when it is not there.</param>
	/// <returns>The limit.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value is not a whole number above zero.</exception>
	public static int MaxResponseBytes(string connectionName, string? setting)
	{
		if (setting is null)
		{
			return DEFAULT_RESPONSE_BYTES;
		}

		return int.TryParse(setting, NumberStyles.None, CultureInfo.InvariantCulture, out int bytes) && bytes > 0
			? bytes
			: throw new InvalidOperationException($"The setting '{MAX_RESPONSE_BYTES}' of the connection '{connectionName}' is not a whole number above zero.");
	}
}
